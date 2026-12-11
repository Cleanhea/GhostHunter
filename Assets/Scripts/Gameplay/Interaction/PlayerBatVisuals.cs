using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostHunter.Gameplay.Interaction
{
    /// <summary>
    /// 상점 야구 배트의 1인칭 뷰모델(오른손 거치 · 숨쉬기/이동 흔들림 · 3단계 홈런 스윙)과
    /// 3인칭 월드 모델(장착 시 오른손 준비 자세 + 풀 스윙, 비장착 보유 시 등 뒤 대각선 패용)을 관리한다.
    /// <para>
    /// <see cref="PlayerShoveController"/> 가 소유하며, Player 프리팹 수정 없이 런타임에 생성·해제한다.
    /// 로컬 소유자는 1인칭 뷰모델만 보고, 다른 플레이어·관전자는 3인칭 모델만 본다.
    /// </para>
    /// </summary>
    internal sealed class PlayerBatVisuals
    {
        private const float SwingDuration = 0.38f;
        private const float EquipRaiseDuration = 0.22f;

        // 1인칭 카메라 로컬 기준(오른쪽 하단에서 우측 상단으로 비스듬히 세워 크로스헤어를 가리지 않음).
        private static readonly Vector3 FpRestPos = new(0.34f, -0.33f, 0.55f);
        private static readonly Quaternion FpRestRot = Quaternion.Euler(20f, -14f, 16f);

        // 3인칭 손 거치(오른손 높이 기준 오프셋 — 캐릭터 우측 전방으로 확 드러나는 준비 자세).
        private static readonly Vector3 TpHeldLocalOffset = new(0.32f, 0f, 0.20f);
        private static readonly Quaternion TpHeldRot = Quaternion.Euler(24f, -10f, -18f);

        // 3인칭 등 뒤 패용(왼쪽 허리에서 오른쪽 어깨 위로 비스듬히 솟아 배럴 띠가 정면에서도 보임).
        private static readonly Vector3 TpBackLocalOffset = new(-0.14f, 0f, -0.23f);
        private static readonly Quaternion TpBackRot = Quaternion.Euler(-8f, 0f, -38f);

        private readonly Transform _playerRoot;
        private readonly Transform _cameraTransform;
        private readonly PlayerMotor _motor;
        private readonly MouthCarrySettings _settings;

        private GameObject _fpRoot;
        private Transform _fpBat;
        private GameObject _tpRoot;
        private Transform _tpBat;

        private Mesh _ownedFallbackMesh;
        private Material[] _ownedFallbackMaterials;
        private Texture2D _ownedFallbackTexture;

        private bool _built;
        private bool _wasFpVisible;
        private float _equipElapsed = EquipRaiseDuration;
        private bool _swingActive;
        private float _swingElapsed;
        private float _bobPhase;
        private Vector3 _lastPlayerPos;
        private bool _hasLastPos;

        public bool IsFirstPersonVisible => _fpRoot != null && _fpRoot.activeSelf;
        public bool IsThirdPersonVisible => _tpRoot != null && _tpRoot.activeSelf;
        public bool IsThirdPersonHolstered { get; private set; }
        public bool IsSwinging => _swingActive;

        public PlayerBatVisuals(
            Transform playerRoot,
            Camera playerCamera,
            PlayerMotor motor,
            MouthCarrySettings settings)
        {
            _playerRoot = playerRoot;
            _cameraTransform = playerCamera != null ? playerCamera.transform : null;
            _motor = motor;
            _settings = settings;
        }

        public void TriggerSwing()
        {
            _swingActive = true;
            _swingElapsed = 0f;
        }

        public void UpdateVisuals(
            bool isOwner,
            bool hasBat,
            bool isEquipped,
            bool alive,
            bool isBurrowed,
            bool lookLocked,
            float deltaTime)
        {
            if (_swingActive)
            {
                _swingElapsed += deltaTime;
                if (_swingElapsed >= SwingDuration)
                {
                    _swingActive = false;
                    _swingElapsed = 0f;
                }
            }

            bool visibleAny = hasBat && alive && !isBurrowed;
            if (!visibleAny)
            {
                SetActive(_fpRoot, false);
                SetActive(_tpRoot, false);
                _wasFpVisible = false;
                IsThirdPersonHolstered = false;
                return;
            }

            EnsureBuilt();

            // 1인칭 뷰모델 — 로컬 소유자이고 배트를 들고 있으며 카지노 착석(LookLocked) 중이 아닐 때만 표시.
            bool showFp = isOwner && isEquipped && !lookLocked && _fpRoot != null;
            SetActive(_fpRoot, showFp);
            if (showFp)
            {
                if (!_wasFpVisible)
                    _equipElapsed = 0f;
                _equipElapsed = Mathf.Min(EquipRaiseDuration, _equipElapsed + deltaTime);
                UpdateFirstPersonPose(deltaTime);
            }
            _wasFpVisible = showFp;

            // 3인칭 월드 모델 — 원격 피어(다른 플레이어·관전자)에게 항상 표시(장착=손, 비장착/착석=등 뒤 패용).
            bool showTp = !isOwner && _tpRoot != null;
            SetActive(_tpRoot, showTp);
            if (showTp)
            {
                bool held = isEquipped && !lookLocked;
                IsThirdPersonHolstered = !held;
                UpdateThirdPersonPose(held);
            }
            else
            {
                IsThirdPersonHolstered = false;
            }
        }

        public void HideAll()
        {
            SetActive(_fpRoot, false);
            SetActive(_tpRoot, false);
            _wasFpVisible = false;
            _swingActive = false;
            IsThirdPersonHolstered = false;
        }

        public void Dispose()
        {
            DestroySafe(_fpRoot);
            _fpRoot = null;
            _fpBat = null;

            DestroySafe(_tpRoot);
            _tpRoot = null;
            _tpBat = null;

            DestroySafe(_ownedFallbackMesh);
            _ownedFallbackMesh = null;

            if (_ownedFallbackMaterials != null)
            {
                for (int i = 0; i < _ownedFallbackMaterials.Length; i++)
                    DestroySafe(_ownedFallbackMaterials[i]);
                _ownedFallbackMaterials = null;
            }

            DestroySafe(_ownedFallbackTexture);
            _ownedFallbackTexture = null;

            _built = false;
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

        private void EnsureBuilt()
        {
            if (_built)
                return;
            _built = true;

            ResolveMeshAndMaterials(out Mesh mesh, out Material[] materials);

            if (_cameraTransform != null)
            {
                _fpRoot = new GameObject("BatView_FirstPerson");
                _fpRoot.transform.SetParent(_cameraTransform, false);
                _fpRoot.transform.localPosition = Vector3.zero;
                _fpRoot.transform.localRotation = Quaternion.identity;
                _fpRoot.transform.localScale = Vector3.one;

                _fpBat = CreateBatMeshObject("BaseballBatMesh", _fpRoot.transform, mesh, materials, castShadows: false);
                _fpBat.localPosition = FpRestPos;
                _fpBat.localRotation = FpRestRot;
                _fpRoot.SetActive(false);
            }

            if (_playerRoot != null)
            {
                _tpRoot = new GameObject("BatView_ThirdPerson");
                _tpRoot.transform.SetParent(_playerRoot, false);
                _tpRoot.transform.localPosition = Vector3.zero;
                _tpRoot.transform.localRotation = Quaternion.identity;
                _tpRoot.transform.localScale = Vector3.one;

                _tpBat = CreateBatMeshObject("BaseballBatMesh", _tpRoot.transform, mesh, materials, castShadows: true);
                _tpBat.localPosition = TpHeldLocalOffset;
                _tpBat.localRotation = TpHeldRot;
                _tpRoot.SetActive(false);
            }
        }

        private void ResolveMeshAndMaterials(out Mesh mesh, out Material[] materials)
        {
            mesh = _settings != null ? _settings.BatMesh : null;
            if (mesh == null)
            {
                _ownedFallbackMesh = BaseballBatMeshBuilder.BuildMesh("SM_BaseballBat_Runtime");
                mesh = _ownedFallbackMesh;
            }

            Material[] assetMaterials = _settings != null ? _settings.BatMaterials : null;
            bool validAssetMats = assetMaterials != null && assetMaterials.Length >= BaseballBatMeshBuilder.SubmeshCount;
            if (validAssetMats)
            {
                for (int i = 0; i < BaseballBatMeshBuilder.SubmeshCount; i++)
                {
                    if (assetMaterials[i] == null)
                    {
                        validAssetMats = false;
                        break;
                    }
                }
            }

            if (validAssetMats)
            {
                materials = assetMaterials;
                return;
            }

            _ownedFallbackMaterials = BaseballBatMeshBuilder.CreateRuntimeMaterials(out _ownedFallbackTexture);
            materials = _ownedFallbackMaterials;
        }

        private static Transform CreateBatMeshObject(
            string name,
            Transform parent,
            Mesh mesh,
            Material[] materials,
            bool castShadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = castShadows;
            return go.transform;
        }

        private void UpdateFirstPersonPose(float deltaTime)
        {
            // 이동 속도 기반 자연스러운 걷기·호흡 흔들림.
            float speed = 0f;
            if (_playerRoot != null)
            {
                Vector3 currentPos = _playerRoot.position;
                if (_hasLastPos && deltaTime > 1e-4f)
                {
                    Vector3 flatDelta = currentPos - _lastPlayerPos;
                    flatDelta.y = 0f;
                    speed = Mathf.Clamp(flatDelta.magnitude / deltaTime, 0f, 8f);
                }
                _lastPlayerPos = currentPos;
                _hasLastPos = true;
            }

            _bobPhase += deltaTime * (2.2f + speed * 1.45f);
            float moveRatio = Mathf.Clamp01(speed / 5f);
            float bobX = Mathf.Cos(_bobPhase) * (0.004f + 0.014f * moveRatio);
            float bobY = Mathf.Sin(_bobPhase * 2f) * (0.005f + 0.011f * moveRatio);

            // 장착 꺼내기(raise) 보간.
            float equipT = Mathf.Clamp01(_equipElapsed / EquipRaiseDuration);
            float equipEase = 1f - Mathf.Pow(1f - equipT, 3f);
            Vector3 equipOffset = Vector3.Lerp(new Vector3(0.05f, -0.34f, -0.08f), Vector3.zero, equipEase);
            Quaternion equipRot = Quaternion.Slerp(Quaternion.Euler(-38f, 18f, -24f), Quaternion.identity, equipEase);

            // 3단계 홈런 스윙 곡선(0..0.08 예비동작 → 0.08..0.17 강타 휘두르기 → 0.17..0.38 팔로스루 복귀).
            Vector3 swingPos = Vector3.zero;
            Quaternion swingRot = Quaternion.identity;
            if (_swingActive)
                EvaluateFirstPersonSwing(_swingElapsed / SwingDuration, out swingPos, out swingRot);

            _fpBat.localPosition = FpRestPos + new Vector3(bobX, bobY, 0f) + equipOffset + swingPos;
            _fpBat.localRotation = FpRestRot * equipRot * swingRot;
        }

        private void UpdateThirdPersonPose(bool held)
        {
            float eyeHeight = _motor != null ? _motor.CameraLocalHeight : 1.2f;
            float clampedEye = Mathf.Clamp(eyeHeight, 0.35f, 1.8f);

            if (!held)
            {
                Vector3 backPos = new(TpBackLocalOffset.x, clampedEye * 0.46f, TpBackLocalOffset.z);
                _tpBat.localPosition = backPos;
                _tpBat.localRotation = TpBackRot;
                return;
            }

            Vector3 handPos = new(TpHeldLocalOffset.x, clampedEye * 0.54f, TpHeldLocalOffset.z);
            Vector3 swingPos = Vector3.zero;
            Quaternion swingRot = Quaternion.identity;
            if (_swingActive)
                EvaluateThirdPersonSwing(_swingElapsed / SwingDuration, out swingPos, out swingRot);

            _tpBat.localPosition = handPos + swingPos;
            _tpBat.localRotation = TpHeldRot * swingRot;
        }

        private static void EvaluateFirstPersonSwing(float t, out Vector3 posOffset, out Quaternion rotOffset)
        {
            // Phase 1: 0.00 ~ 0.21 빠른 백스윙
            // Phase 2: 0.21 ~ 0.45 폭발적 대각선 홈런 휘두르기
            // Phase 3: 0.45 ~ 1.00 팔로스루 후 원위치 복귀
            Vector3 windPos = new(0.14f, 0.07f, -0.10f);
            Vector3 windEuler = new(-24f, 30f, -34f);

            Vector3 slashPos = new(-0.52f, -0.05f, 0.18f);
            Vector3 slashEuler = new(66f, -92f, 76f);

            if (t < 0.21f)
            {
                float p = SmoothOut(t / 0.21f);
                posOffset = Vector3.Lerp(Vector3.zero, windPos, p);
                rotOffset = Quaternion.Euler(Vector3.Lerp(Vector3.zero, windEuler, p));
                return;
            }

            if (t < 0.45f)
            {
                float p = SmoothInOut((t - 0.21f) / 0.24f);
                posOffset = Vector3.Lerp(windPos, slashPos, p);
                rotOffset = Quaternion.Euler(Vector3.Lerp(windEuler, slashEuler, p));
                return;
            }

            float recover = SmoothOut((t - 0.45f) / 0.55f);
            posOffset = Vector3.Lerp(slashPos, Vector3.zero, recover);
            rotOffset = Quaternion.Euler(Vector3.Lerp(slashEuler, Vector3.zero, recover));
        }

        private static void EvaluateThirdPersonSwing(float t, out Vector3 posOffset, out Quaternion rotOffset)
        {
            Vector3 windPos = new(0.12f, 0.08f, -0.14f);
            Vector3 windEuler = new(-28f, 54f, -26f);

            Vector3 slashPos = new(-0.42f, 0.04f, 0.26f);
            Vector3 slashEuler = new(78f, -124f, 44f);

            if (t < 0.21f)
            {
                float p = SmoothOut(t / 0.21f);
                posOffset = Vector3.Lerp(Vector3.zero, windPos, p);
                rotOffset = Quaternion.Euler(Vector3.Lerp(Vector3.zero, windEuler, p));
                return;
            }

            if (t < 0.45f)
            {
                float p = SmoothInOut((t - 0.21f) / 0.24f);
                posOffset = Vector3.Lerp(windPos, slashPos, p);
                rotOffset = Quaternion.Euler(Vector3.Lerp(windEuler, slashEuler, p));
                return;
            }

            float recover = SmoothOut((t - 0.45f) / 0.55f);
            posOffset = Vector3.Lerp(slashPos, Vector3.zero, recover);
            rotOffset = Quaternion.Euler(Vector3.Lerp(slashEuler, Vector3.zero, recover));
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

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }
    }
}
