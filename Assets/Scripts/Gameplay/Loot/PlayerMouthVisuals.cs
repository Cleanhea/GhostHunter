using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostHunter.Gameplay.Loot
{
    /// <summary>
    /// 입 운반(물기·끌기·뱉기·자동 반출)의 1인칭 두더지 주둥이·앞니 3D 뷰모델, 3인칭 고개 숙여 물기 프로시저럴 포즈,
    /// 카메라 턱 런지/힘주기 스웨이, 바닥 마찰 먼지·마찰음·물기/뱉기/자동 반출 이펙트를 통합 제어한다.
    /// <para>
    /// <see cref="PlayerMouth"/> 가 소유하며 <c>Player.prefab</c> 수정이나 새 네트워크 상태 없이
    /// 기존 복제 상태(<see cref="PlayerMouth.DraggedFurnitureId"/> · <see cref="PlayerMouth.Contents"/>)의 변화만 관찰해
    /// 모든 피어(호스트·원격 클라이언트)가 동일한 연출을 재생한다.
    /// </para>
    /// </summary>
    public sealed class PlayerMouthVisuals
    {
        public enum JawAction : byte
        {
            None,
            DragChomp,
            SwallowChomp,
            SpitRelease,
        }

        private const float DragChompDuration = 0.24f;
        private const float SwallowChompDuration = 0.30f;
        private const float SpitReleaseDuration = 0.24f;
        private const float DustMinInterval = 0.10f;
        private const float DustMaxInterval = 0.19f;

        // 1인칭 카메라 로컬 기준 — 하단 중앙(시야 32° 아래)에서 앞니가 MouthAnchor 방향의 가구 모서리를 직접 문다.
        private static readonly Vector3 FpMouthBasePos = new(0f, -0.142f, 0.165f);
        private static readonly Quaternion FpMouthBaseRot = Quaternion.Euler(14f, 0f, 0f);
        private static readonly Vector3 FpLowerHingeLocalPos = new(0f, -0.022f, 0.008f);

        private readonly Transform _playerRoot;
        private Camera _camera;
        private readonly PlayerLook _look;

        // 1인칭 두더지 주둥이·앞니 뷰모델
        private GameObject _fpRoot;
        private Transform _fpPivot;
        private Transform _fpUpperJaw;
        private Transform _fpLowerJaw;
        private Mesh _upperMesh;
        private Mesh _lowerMesh;
        private Material[] _materials;
        private bool _fpBuilt;

        // 3인칭 휴머노이드 본 캐시(Animator.LateUpdate 뒤에 프로시저럴 물기 자세를 얹는다)
        private Animator _animator;
        private Transform _spineBone;
        private Transform _chestBone;
        private Transform _neckBone;
        private Transform _headBone;
        private Transform _leftArmBone;
        private Transform _rightArmBone;
        private bool _bonesResolved;

        // 상태 전이 추적(모든 피어 공통)
        private bool _stateInitialized;
        private ulong _prevDraggedId = PlayerMouth.NoObject;
        private int _prevContentCount;
        private FurnitureGrabTarget _prevDraggedTarget;
        private Vector3 _lastDraggedWorldPos;
        private Vector3 _lastDraggedStepPos;
        private bool _hasLastDraggedStepPos;
        private float _draggedPlanarSpeed;
        private Vector3 _draggedPlanarVelocity;
        private float _nextDustAt;
        private int _scrapeVoiceHandle = -1;

        // 1인칭·3인칭 애니메이션 상태
        private JawAction _action = JawAction.None;
        private float _actionElapsed;
        private float _actionDuration;
        private float _jawBobPhase;
        private float _tpDragWeight;
        private float _tpPulseWeight;
        private float _tpPulseDirection; // +1 = 물기 숙임, -1 = 뱉기 젖힘
        private float _currentTension;

        /// <summary>테스트·진단용 — 1인칭 두더지 주둥이·앞니 뷰모델이 현재 표시 중인가.</summary>
        public bool IsFirstPersonVisible => _fpRoot != null && _fpRoot.activeSelf;

        /// <summary>테스트·진단용 — 현재 계산된 끌기 장력(0~1).</summary>
        public float CurrentTension => _currentTension;

        /// <summary>테스트·진단용 — 3인칭 고개 숙여 물기 자세 블렌드 가중치(0~1).</summary>
        public float ThirdPersonPoseWeight => _tpDragWeight;

        public PlayerMouthVisuals(Transform playerRoot, Camera camera, PlayerLook look)
        {
            _playerRoot = playerRoot;
            _camera = camera;
            _look = look;
        }

        /// <summary>스폰 직후 기존 복제 상태를 기준점으로 잡아 불필요한 초기 물기음 재생을 막는다.</summary>
        public void SyncInitialState(ulong draggedId, int contentCount)
        {
            _prevDraggedId = draggedId;
            _prevContentCount = contentCount;
            _stateInitialized = true;
        }

        /// <summary>
        /// 매 프레임 <c>LateUpdate</c>(Animator 평가 직후)에서 호출해 1인칭 주둥이·카메라·3인칭 자세·이펙트·효과음을 갱신한다.
        /// </summary>
        public void Tick(
            bool isOwner,
            bool alive,
            bool isBurrowed,
            bool lookLocked,
            ulong currentDraggedId,
            int currentContentCount,
            bool hasDraggedTarget,
            FurnitureGrabTarget draggedTarget,
            Vector3 mouthAnchor,
            Vector3 flatForward,
            MouthCarrySettings settings,
            float deltaTime,
            Camera cameraOverride = null)
        {
            if (cameraOverride != null && _camera == null)
                _camera = cameraOverride;
            if (!_stateInitialized)
                SyncInitialState(currentDraggedId, currentContentCount);

            if (!alive || isBurrowed)
            {
                StopDragContinuous(isOwner);
                SetFirstPersonActive(false);
                _tpDragWeight = 0f;
                _tpPulseWeight = 0f;
                _action = JawAction.None;
                _prevDraggedId = currentDraggedId;
                _prevContentCount = currentContentCount;
                _prevDraggedTarget = hasDraggedTarget ? draggedTarget : null;
                return;
            }

            // 1) 복제 상태 전이 감지 → 물기/삼키기/뱉기/자동 반출 연출 발동
            DetectTransitions(
                isOwner,
                currentDraggedId,
                currentContentCount,
                hasDraggedTarget,
                draggedTarget,
                mouthAnchor,
                flatForward,
                settings);

            // 2) 끌고 있는 가구의 속도·장력·바닥 먼지·마찰음 갱신
            bool activeDrag = currentDraggedId != PlayerMouth.NoObject && hasDraggedTarget && draggedTarget != null;
            if (activeDrag)
            {
                UpdateDragPhysicsTelemetry(draggedTarget, mouthAnchor, settings, isOwner, deltaTime);
            }
            else
            {
                StopDragContinuous(isOwner);
            }

            // 3) 턱 액션 타이머 진행
            if (_action != JawAction.None)
            {
                _actionElapsed += deltaTime;
                if (_actionElapsed >= _actionDuration)
                {
                    _action = JawAction.None;
                    _actionElapsed = 0f;
                    _actionDuration = 0f;
                }
            }

            // 4) 1인칭 두더지 주둥이·앞니 3D 뷰모델 갱신
            bool viewmodelAllowed = isOwner
                && !lookLocked
                && _camera != null
                && (settings == null || settings.BiteViewmodelEnabled);
            bool showFp = viewmodelAllowed && (activeDrag || _action != JawAction.None);
            if (showFp)
            {
                EnsureFirstPersonBuilt();
                SetFirstPersonActive(true);
                UpdateFirstPersonMouth(activeDrag, draggedTarget, deltaTime);
            }
            else
            {
                SetFirstPersonActive(false);
            }

            // 5) 3인칭 고개 숙여 물기 자세(Animator 평가 직후 LateUpdate에서 본 회전 가산)
            UpdateThirdPersonBitePose(activeDrag, draggedTarget, deltaTime);
        }

        public void HideAll(bool isOwner)
        {
            StopDragContinuous(isOwner);
            SetFirstPersonActive(false);
            _action = JawAction.None;
            _tpDragWeight = 0f;
            _tpPulseWeight = 0f;
            _stateInitialized = false;
            _prevDraggedId = PlayerMouth.NoObject;
            _prevDraggedTarget = null;
            _prevContentCount = 0;
        }

        public void Dispose()
        {
            ReleaseScrape();
            DestroySafe(_fpRoot);
            _fpRoot = null;
            _fpPivot = null;
            _fpUpperJaw = null;
            _fpLowerJaw = null;
            DestroySafe(_upperMesh);
            _upperMesh = null;
            DestroySafe(_lowerMesh);
            _lowerMesh = null;
            if (_materials != null)
            {
                for (int i = 0; i < _materials.Length; i++)
                    DestroySafe(_materials[i]);
                _materials = null;
            }
            _fpBuilt = false;
        }

        // ───────────────────────── 순수 계산 규칙(EditMode 테스트 가능) ─────────────────────────

        /// <summary>입 고정점과 가구 문 점 사이 간격으로 현재 끌기 장력(0~1)을 계산한다.</summary>
        public static float ComputeDragTension(
            Vector3 mouthAnchor,
            Vector3 gripWorld,
            float slack,
            float maxDistance)
        {
            float dist = Vector3.Distance(mouthAnchor, gripWorld);
            float low = Mathf.Max(0.01f, slack * 0.5f);
            float high = Mathf.Max(low + 0.05f, maxDistance * 1.15f);
            return Mathf.Clamp01((dist - low) / (high - low));
        }

        /// <summary>
        /// 1인칭 두더지 상악·하악의 물기·삼키기·뱉기 모션 곡선(예비 벌림 → 콱 깨물기 → 탄성 복귀)을 평가한다.
        /// </summary>
        public static void EvaluateJawAction(
            JawAction action,
            float normalizedTime,
            out float upperPitchDeg,
            out float lowerPitchDeg,
            out Vector3 positionOffset)
        {
            float t = Mathf.Clamp01(normalizedTime);
            upperPitchDeg = 0f;
            lowerPitchDeg = 0f;
            positionOffset = Vector3.zero;

            switch (action)
            {
                case JawAction.DragChomp:
                    if (t < 0.34f)
                    {
                        // 0..34%: 아래에서 솟으며 입을 크게 벌림(예비동작)
                        float p = SmoothOut(t / 0.34f);
                        upperPitchDeg = Mathf.Lerp(10f, -18f, p);
                        lowerPitchDeg = Mathf.Lerp(-4f, 34f, p);
                        positionOffset = Vector3.Lerp(new Vector3(0f, -0.085f, -0.03f), new Vector3(0f, 0.016f, 0.022f), p);
                    }
                    else if (t < 0.66f)
                    {
                        // 34..66%: 콱! 앞니로 가구 모서리를 깨무는 빠른 닫힘 + 전방 런지
                        float p = SmoothInOut((t - 0.34f) / 0.32f);
                        upperPitchDeg = Mathf.Lerp(-18f, 7f, p);
                        lowerPitchDeg = Mathf.Lerp(34f, -6f, p);
                        positionOffset = Vector3.Lerp(new Vector3(0f, 0.016f, 0.022f), new Vector3(0f, -0.008f, 0.032f), p);
                    }
                    else
                    {
                        // 66..100%: 꽉 문 상태로 탄성 안착
                        float p = SmoothOut((t - 0.66f) / 0.34f);
                        upperPitchDeg = Mathf.Lerp(7f, 0f, p);
                        lowerPitchDeg = Mathf.Lerp(-6f, 0f, p);
                        positionOffset = Vector3.Lerp(new Vector3(0f, -0.008f, 0.032f), Vector3.zero, p);
                    }
                    break;

                case JawAction.SwallowChomp:
                    if (t < 0.30f)
                    {
                        float p = SmoothOut(t / 0.30f);
                        upperPitchDeg = Mathf.Lerp(12f, -20f, p);
                        lowerPitchDeg = Mathf.Lerp(-2f, 38f, p);
                        positionOffset = Vector3.Lerp(new Vector3(0f, -0.095f, -0.03f), new Vector3(0f, 0.014f, 0.028f), p);
                    }
                    else if (t < 0.62f)
                    {
                        float p = SmoothInOut((t - 0.30f) / 0.32f);
                        upperPitchDeg = Mathf.Lerp(-20f, 8f, p);
                        lowerPitchDeg = Mathf.Lerp(38f, -5f, p);
                        positionOffset = Vector3.Lerp(new Vector3(0f, 0.014f, 0.028f), new Vector3(0f, -0.012f, 0.006f), p);
                    }
                    else
                    {
                        float p = SmoothOut((t - 0.62f) / 0.38f);
                        upperPitchDeg = Mathf.Lerp(8f, 14f, p);
                        lowerPitchDeg = Mathf.Lerp(-5f, -2f, p);
                        positionOffset = Vector3.Lerp(new Vector3(0f, -0.012f, 0.006f), new Vector3(0f, -0.105f, -0.04f), p);
                    }
                    break;

                case JawAction.SpitRelease:
                    if (t < 0.38f)
                    {
                        float p = SmoothOut(t / 0.38f);
                        upperPitchDeg = Mathf.Lerp(0f, -19f, p);
                        lowerPitchDeg = Mathf.Lerp(0f, 35f, p);
                        positionOffset = Vector3.Lerp(Vector3.zero, new Vector3(0f, 0.012f, 0.024f), p);
                    }
                    else
                    {
                        float p = SmoothOut((t - 0.38f) / 0.62f);
                        upperPitchDeg = Mathf.Lerp(-19f, 12f, p);
                        lowerPitchDeg = Mathf.Lerp(35f, 4f, p);
                        positionOffset = Vector3.Lerp(new Vector3(0f, 0.012f, 0.024f), new Vector3(0f, -0.105f, -0.04f), p);
                    }
                    break;
            }
        }

        // ───────────────────────── 전이 감지 · 이펙트 · 효과음 ─────────────────────────

        private void DetectTransitions(
            bool isOwner,
            ulong currentDraggedId,
            int currentContentCount,
            bool hasDraggedTarget,
            FurnitureGrabTarget draggedTarget,
            Vector3 mouthAnchor,
            Vector3 flatForward,
            MouthCarrySettings settings)
        {
            float camScale = settings != null ? settings.BiteCameraEffectScale : 1f;

            // A) 큰 가구 끌기 시작
            if (_prevDraggedId == PlayerMouth.NoObject && currentDraggedId != PlayerMouth.NoObject)
            {
                TriggerAction(JawAction.DragChomp, DragChompDuration);
                _tpPulseWeight = 1f;
                _tpPulseDirection = 1f;
                _hasLastDraggedStepPos = false;
                _draggedPlanarSpeed = 0f;
                _draggedPlanarVelocity = Vector3.zero;

                Vector3 bitePoint = hasDraggedTarget && draggedTarget != null
                    ? draggedTarget.GripWorldPosition
                    : mouthAnchor;
                if (hasDraggedTarget && draggedTarget != null)
                    _lastDraggedWorldPos = draggedTarget.transform.position;
                else
                    _lastDraggedWorldPos = bitePoint;

                if (isOwner && _look != null)
                    _look.PlayMouthBitePunch(isDrag: true, camScale);
                MouthCarryEffectRunner.PlayBiteDrag(bitePoint, flatForward, settings, isOwner);
            }
            // B) 큰 가구 끌기 종료(자동 반출 vs 수동 놓기/피격)
            else if (_prevDraggedId != PlayerMouth.NoObject && currentDraggedId == PlayerMouth.NoObject)
            {
                bool autoDelivered = _prevDraggedTarget != null && _prevDraggedTarget.IsDelivered;
                TriggerAction(JawAction.SpitRelease, SpitReleaseDuration);
                _tpPulseWeight = 0.85f;
                _tpPulseDirection = -1f;

                if (autoDelivered)
                {
                    if (isOwner && _look != null)
                        _look.PlayMouthSpitPunch(wasDrag: true, camScale * 0.65f);
                    MouthCarryEffectRunner.PlayDeliveryPop(_lastDraggedWorldPos, settings, isOwner);
                }
                else
                {
                    if (isOwner && _look != null)
                        _look.PlayMouthSpitPunch(wasDrag: true, camScale);
                    MouthCarryEffectRunner.PlaySpitOrRelease(mouthAnchor, flatForward, wasDrag: true, settings, isOwner);
                }
            }

            // C) 입 안 재물 삼키기 / 뱉기
            if (currentContentCount > _prevContentCount)
            {
                if (currentDraggedId == PlayerMouth.NoObject)
                    TriggerAction(JawAction.SwallowChomp, SwallowChompDuration);
                _tpPulseWeight = 0.85f;
                _tpPulseDirection = 1f;
                if (isOwner && _look != null)
                    _look.PlayMouthBitePunch(isDrag: false, camScale);
                MouthCarryEffectRunner.PlayBiteSwallow(mouthAnchor, flatForward, settings, isOwner);
            }
            else if (currentContentCount < _prevContentCount)
            {
                if (currentDraggedId == PlayerMouth.NoObject)
                    TriggerAction(JawAction.SpitRelease, SpitReleaseDuration);
                _tpPulseWeight = 0.85f;
                _tpPulseDirection = -1f;
                if (isOwner && _look != null)
                    _look.PlayMouthSpitPunch(wasDrag: false, camScale);
                MouthCarryEffectRunner.PlaySpitOrRelease(mouthAnchor, flatForward, wasDrag: false, settings, isOwner);
            }

            _prevDraggedId = currentDraggedId;
            _prevContentCount = currentContentCount;
            if (hasDraggedTarget && draggedTarget != null)
                _prevDraggedTarget = draggedTarget;
            else if (currentDraggedId == PlayerMouth.NoObject)
                _prevDraggedTarget = null;
        }

        private void TriggerAction(JawAction action, float duration)
        {
            _action = action;
            _actionElapsed = 0f;
            _actionDuration = duration;
        }

        private void UpdateDragPhysicsTelemetry(
            FurnitureGrabTarget dragged,
            Vector3 mouthAnchor,
            MouthCarrySettings settings,
            bool isOwner,
            float deltaTime)
        {
            Vector3 worldPos = dragged.transform.position;
            Vector3 gripPos = dragged.GripWorldPosition;
            _lastDraggedWorldPos = worldPos;

            if (_hasLastDraggedStepPos && deltaTime > 1e-4f)
            {
                Vector3 rawVel = (worldPos - _lastDraggedStepPos) / deltaTime;
                rawVel.y = 0f;
                Vector3 clamped = Vector3.ClampMagnitude(rawVel, 12f);
                float alpha = 1f - Mathf.Exp(-12f * deltaTime);
                _draggedPlanarVelocity = Vector3.Lerp(_draggedPlanarVelocity, clamped, alpha);
                _draggedPlanarSpeed = _draggedPlanarVelocity.magnitude;
            }
            _lastDraggedStepPos = worldPos;
            _hasLastDraggedStepPos = true;

            float slack = settings != null ? settings.DragTetherSlack : 0.08f;
            float maxDist = settings != null ? settings.DragTetherMaxDistance : 0.25f;
            float targetTension = ComputeDragTension(mouthAnchor, gripPos, slack, maxDist);
            _currentTension = Mathf.Lerp(_currentTension, targetTension, 1f - Mathf.Exp(-14f * deltaTime));

            // 1인칭 카메라 힘주기 스웨이·장력 떨림
            if (isOwner && _look != null)
            {
                Vector3 pullWorld = gripPos - mouthAnchor;
                Vector3 localPull = _playerRoot != null
                    ? _playerRoot.InverseTransformDirection(pullWorld)
                    : pullWorld;
                if (localPull.sqrMagnitude > 1e-4f)
                    localPull.Normalize();
                float weightRatio = Mathf.Clamp01(dragged.PhysicsMass / 40f);
                float camScale = settings != null ? settings.BiteCameraEffectScale : 1f;
                _look.SetMouthDragMotion(_draggedPlanarSpeed, _currentTension, localPull, weightRatio, camScale);
            }

            // 바닥 끌림 먼지 + 드르륵 마찰음(실제로 움직이고 바닥 근처일 때만)
            bool nearFloor = _playerRoot == null || worldPos.y <= _playerRoot.position.y + 1.45f;
            if (nearFloor && _draggedPlanarSpeed > 0.45f && Time.time >= _nextDustAt)
            {
                float speedT = Mathf.Clamp01((_draggedPlanarSpeed - 0.45f) / 3.5f);
                _nextDustAt = Time.time + Mathf.Lerp(DustMaxInterval, DustMinInterval, speedT);
                float floorY = _playerRoot != null ? _playerRoot.position.y : worldPos.y - 0.4f;
                Vector3 dustPos = new(worldPos.x, Mathf.Min(worldPos.y, floorY + 0.05f), worldPos.z);
                float effectScale = settings != null ? settings.BiteEffectScale : 1f;
                MouthCarryEffectRunner.SpawnDragDust(dustPos, _draggedPlanarVelocity, effectScale);
            }

            if (_scrapeVoiceHandle < 0)
                _scrapeVoiceHandle = MouthCarryEffectRunner.AcquireScrapeVoice();
            if (_scrapeVoiceHandle >= 0)
            {
                MouthCarryEffectRunner.UpdateScrapeVoice(
                    _scrapeVoiceHandle,
                    worldPos,
                    nearFloor ? _draggedPlanarSpeed : 0f,
                    dragged.PhysicsMass,
                    settings,
                    isOwner);
            }
        }

        private void StopDragContinuous(bool isOwner)
        {
            _hasLastDraggedStepPos = false;
            _draggedPlanarSpeed = 0f;
            _draggedPlanarVelocity = Vector3.zero;
            _currentTension = 0f;
            ReleaseScrape();
            if (isOwner && _look != null)
                _look.ClearMouthDragMotion();
        }

        private void ReleaseScrape()
        {
            if (_scrapeVoiceHandle >= 0)
            {
                MouthCarryEffectRunner.ReleaseScrapeVoice(_scrapeVoiceHandle);
                _scrapeVoiceHandle = -1;
            }
        }

        // ───────────────────────── 1인칭 두더지 주둥이·앞니 뷰모델 ─────────────────────────

        private void EnsureFirstPersonBuilt()
        {
            if (_fpBuilt || _camera == null)
                return;
            _fpBuilt = true;

            _upperMesh = MoleMouthMeshBuilder.BuildUpperJawMesh();
            _lowerMesh = MoleMouthMeshBuilder.BuildLowerJawMesh();
            _materials = MoleMouthMeshBuilder.CreateRuntimeMaterials();

            _fpRoot = new GameObject("MoleMouthView_FirstPerson");
            _fpRoot.transform.SetParent(_camera.transform, false);
            _fpRoot.transform.localPosition = Vector3.zero;
            _fpRoot.transform.localRotation = Quaternion.identity;
            _fpRoot.transform.localScale = Vector3.one;

            var pivotObj = new GameObject("MouthPivot");
            _fpPivot = pivotObj.transform;
            _fpPivot.SetParent(_fpRoot.transform, false);
            _fpPivot.localPosition = FpMouthBasePos;
            _fpPivot.localRotation = FpMouthBaseRot;

            _fpUpperJaw = CreateViewPart("UpperSnoutAndTeeth", _fpPivot, _upperMesh, _materials);
            _fpLowerJaw = CreateViewPart("LowerJawAndTeeth", _fpPivot, _lowerMesh, _materials);
            _fpLowerJaw.localPosition = FpLowerHingeLocalPos;

            _fpRoot.SetActive(false);
        }

        private static Transform CreateViewPart(string name, Transform parent, Mesh mesh, Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        private void SetFirstPersonActive(bool active)
        {
            if (_fpRoot != null && _fpRoot.activeSelf != active)
                _fpRoot.SetActive(active);
        }

        private void UpdateFirstPersonMouth(bool activeDrag, FurnitureGrabTarget dragged, float deltaTime)
        {
            if (_fpPivot == null || _fpUpperJaw == null || _fpLowerJaw == null)
                return;

            float actionUpper = 0f;
            float actionLower = 0f;
            Vector3 actionOffset = Vector3.zero;
            if (_action != JawAction.None && _actionDuration > 1e-4f)
            {
                EvaluateJawAction(_action, _actionElapsed / _actionDuration,
                    out actionUpper, out actionLower, out actionOffset);
            }

            Vector3 dragOffset = Vector3.zero;
            Vector3 aimEuler = Vector3.zero;
            float clenchUpper = 0f;
            float clenchLower = 0f;

            if (activeDrag && dragged != null)
            {
                // 무거운 가구를 끄는 리드미컬한 턱 힘주기 흔들림
                _jawBobPhase += deltaTime * (3.2f + _draggedPlanarSpeed * 1.9f);
                float moveFactor = Mathf.Clamp01(_draggedPlanarSpeed / 4f);
                float bobX = Mathf.Cos(_jawBobPhase) * (0.0022f + 0.0062f * moveFactor);
                float bobY = Mathf.Sin(_jawBobPhase * 2f) * (0.0018f + 0.0045f * moveFactor);

                // 장력이 높을수록 이를 꽉 악물고 미세하게 떨림
                float tremor = _currentTension > 0.15f
                    ? Mathf.Sin(Time.unscaledTime * 54f) * 0.0022f * _currentTension
                    : 0f;
                dragOffset = new Vector3(bobX + tremor, bobY - 0.005f * _currentTension, -0.014f * _currentTension);
                clenchUpper = 3.2f * _currentTension;
                clenchLower = -4.5f * _currentTension;

                // 가구의 실제 문 점 방향으로 주둥이가 살짝 따라가도록 조준 추적(카메라 공간)
                Vector3 gripCamLocal = _camera.transform.InverseTransformPoint(dragged.GripWorldPosition);
                Vector3 toGrip = gripCamLocal - FpMouthBasePos;
                if (toGrip.z > 0.03f)
                {
                    float yaw = Mathf.Clamp(Mathf.Atan2(toGrip.x, toGrip.z) * Mathf.Rad2Deg * 0.55f, -15f, 15f);
                    float pitch = Mathf.Clamp(-Mathf.Atan2(toGrip.y, toGrip.z) * Mathf.Rad2Deg * 0.45f, -10f, 12f);
                    aimEuler = new Vector3(pitch, yaw, -yaw * 0.35f);
                }
            }

            _fpPivot.localPosition = FpMouthBasePos + actionOffset + dragOffset;
            _fpPivot.localRotation = FpMouthBaseRot * Quaternion.Euler(aimEuler);
            _fpUpperJaw.localRotation = Quaternion.Euler(actionUpper + clenchUpper, 0f, 0f);
            _fpLowerJaw.localRotation = Quaternion.Euler(actionLower + clenchLower, 0f, 0f);
        }

        // ───────────────────────── 3인칭 고개 숙여 물기 프로시저럴 포즈 ─────────────────────────

        private void EnsureThirdPersonBones()
        {
            if (_bonesResolved || _playerRoot == null)
                return;
            _bonesResolved = true;

            _animator = _playerRoot.GetComponentInChildren<Animator>(includeInactive: true);
            if (_animator == null || !_animator.isHuman)
                return;

            _spineBone = _animator.GetBoneTransform(HumanBodyBones.Spine);
            _chestBone = _animator.GetBoneTransform(HumanBodyBones.Chest);
            _neckBone = _animator.GetBoneTransform(HumanBodyBones.Neck);
            _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
            _leftArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _rightArmBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        }

        private void UpdateThirdPersonBitePose(bool activeDrag, FurnitureGrabTarget dragged, float deltaTime)
        {
            float targetDrag = activeDrag ? 1f : 0f;
            float speed = activeDrag ? 9.5f : 7.5f;
            _tpDragWeight = Mathf.MoveTowards(_tpDragWeight, targetDrag, speed * deltaTime);
            _tpPulseWeight = Mathf.MoveTowards(_tpPulseWeight, 0f, 4.2f * deltaTime);

            if (_tpDragWeight <= 0.001f && _tpPulseWeight <= 0.001f)
                return;

            EnsureThirdPersonBones();
            if (_animator == null || !_animator.isActiveAndEnabled || _playerRoot == null)
                return;

            float w = _tpDragWeight;
            float pulse = Mathf.Sin(_tpPulseWeight * Mathf.PI) * _tpPulseDirection;

            // 가구 문 점 상대 각도를 계산해 고개와 주둥이가 실제로 문 점을 향하도록 숙인다.
            float gripYaw = 0f;
            float gripPitch = 18f;
            if (activeDrag && dragged != null && _headBone != null)
            {
                Vector3 localToGrip = _playerRoot.InverseTransformPoint(dragged.GripWorldPosition)
                    - _playerRoot.InverseTransformPoint(_headBone.position);
                float horiz = Mathf.Max(0.08f, Mathf.Sqrt(localToGrip.x * localToGrip.x + localToGrip.z * localToGrip.z));
                gripYaw = Mathf.Clamp(Mathf.Atan2(localToGrip.x, Mathf.Max(0.05f, localToGrip.z)) * Mathf.Rad2Deg, -34f, 34f);
                gripPitch = Mathf.Clamp(-Mathf.Atan2(localToGrip.y, horiz) * Mathf.Rad2Deg, -18f, 34f);
            }

            float strainTremble = w * _currentTension * Mathf.Sin(Time.unscaledTime * 46f) * 2.2f;
            Vector3 playerRight = _playerRoot.right;
            Vector3 playerUp = _playerRoot.up;
            Vector3 playerForward = _playerRoot.forward;

            // 상체 앞으로 숙여 입을 가구 쪽으로 내밀고, 짧은 물기/뱉기 펄스를 얹는다.
            float spinePitch = (11f * w) + (8f * pulse);
            float chestPitch = (13f * w) + (10f * pulse);
            float neckPitch = (gripPitch * 0.40f * w) + (12f * pulse);
            float headPitch = (gripPitch * 0.60f * w) + (16f * pulse);

            ApplyWorldAxisBoneDelta(_spineBone, playerRight, spinePitch);
            ApplyWorldAxisBoneDelta(_chestBone, playerRight, chestPitch);
            ApplyWorldAxisBoneDelta(_chestBone, playerUp, gripYaw * 0.25f * w);
            ApplyWorldAxisBoneDelta(_neckBone, playerRight, neckPitch);
            ApplyWorldAxisBoneDelta(_neckBone, playerUp, gripYaw * 0.35f * w);
            ApplyWorldAxisBoneDelta(_headBone, playerRight, headPitch);
            ApplyWorldAxisBoneDelta(_headBone, playerUp, gripYaw * 0.45f * w + strainTremble);

            // 팔을 살짝 옆·뒤로 벌려 손이 아닌 '입으로 물고 균형 잡으며 끄는' 실루엣을 강조한다.
            if (w > 0.01f)
            {
                ApplyWorldAxisBoneDelta(_leftArmBone, playerForward, -16f * w);
                ApplyWorldAxisBoneDelta(_leftArmBone, playerRight, 14f * w);
                ApplyWorldAxisBoneDelta(_rightArmBone, playerForward, 16f * w);
                ApplyWorldAxisBoneDelta(_rightArmBone, playerRight, 14f * w);
            }
        }

        private static void ApplyWorldAxisBoneDelta(Transform bone, Vector3 worldAxis, float degrees)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.01f)
                return;
            bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
        }

        private static float SmoothOut(float x)
        {
            float c = Mathf.Clamp01(x);
            return 1f - (1f - c) * (1f - c);
        }

        private static float SmoothInOut(float x)
        {
            float c = Mathf.Clamp01(x);
            return c * c * (3f - 2f * c);
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }
    }
}
