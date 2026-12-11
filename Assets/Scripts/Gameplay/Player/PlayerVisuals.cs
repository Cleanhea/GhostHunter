using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Gameplay.Sanity;
using GhostHunter.Gameplay.Recovery;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostHunter.Gameplay.Player
{
    /// <summary>
    /// 생존 몸체와 사망 위치에 남는 서버 물리 시체를 표시한다. 시체는 잡거나 던질 수 없다(2026-11-27 입 운반 개편으로
    /// 시체 잡기를 없앴다) — 쓰러진 자리에 남아 물리로 밀린다 → docs/architecture/death-system.md.
    /// 2026-12-11: 다른 플레이어가 시체를 <b>입에 물어</b>(F) 옮기고 <b>뱉을</b>(R) 수 있다 — 부활 소환진까지 나르는 용도.
    /// 입 안에 있는 동안 시체는 모든 피어에서 숨고(충돌체도 꺼진다) 소환진 판정에서 빠진다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerVisuals : NetworkBehaviour
    {
        private static readonly Dictionary<Collider, PlayerVisuals> CorpseOwners = new();

        [SerializeField] private Renderer[] _bodyRenderers;

        [Tooltip("시체로 복제할 몸 모델 루트(발밑 피벗). 스킨 메시는 렌더러만 복제하면 본이 따라오지 않으므로 " +
                 "본까지 포함한 루트를 복제한다. 비워 두면 첫 몸 렌더러 오브젝트(중심 피벗)를 복제한다.")]
        [SerializeField] private Transform _corpseModel;

        private readonly NetworkVariable<Vector3> _corpsePosition = new(
            Vector3.zero, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<Quaternion> _corpseRotation = new(
            Quaternion.identity, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // 위치·회전 뒤에 선언한다 — 뱉을 때 클라이언트가 새 위치를 먼저 받은 뒤 보이게 된다(필드 순서대로 적용).
        private readonly NetworkVariable<ulong> _corpseCarrier = new(
            NoCorpseCarrier, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>시체를 문 사람이 없음.</summary>
        public const ulong NoCorpseCarrier = ulong.MaxValue;


        private SanityNetworkState _sanity;
        private SpectatorSettings _settings;
        private CharacterController _controller;
        private Camera _ownerCamera;
        private bool _cameraRenderSubscribed;
#if UNITY_EDITOR
        private Animator _ownerAnimator;
        private AnimatorCullingMode _ownerAnimatorCullingMode;
#endif
        private GameObject _corpse;
        private Collider _corpseCollider;
        private Rigidbody _corpseBody;
        private ISceneFlow _sceneFlow;
        private ulong _corpseGeneration;
        private ulong _corpseWitnessId;
        private Vector3 _corpseLiftStart;
        private float _corpseLiftRemaining;

        public bool HasCorpse => _corpse != null;
        public Vector3 CorpsePosition => _corpse != null ? _corpse.transform.position : transform.position;

        /// <summary>시체가 누군가의 입 안에 있다(모든 피어). 숨어 있고 소환진 판정에서 빠진다.</summary>
        public bool IsCorpseCarried => _corpseCarrier.Value != NoCorpseCarrier;

        /// <summary>시체를 입에 문 플레이어의 client id. 없으면 <see cref="NoCorpseCarrier"/>.</summary>
        public ulong CorpseCarrier => _corpseCarrier.Value;

        /// <summary>시체가 바닥에 있어 물 수 있다(쓰러지는 연출 중이어도 된다 — 물면 연출을 끝낸다).</summary>
        public bool CanBiteCorpse => _corpse != null && !IsCorpseCarried;

        /// <summary>시체 충돌체 표면에서 <paramref name="point"/> 에 가장 가까운 점(시체가 없으면 몸 위치).</summary>
        public Vector3 ClosestCorpsePoint(Vector3 point)
            => _corpseCollider != null && _corpseCollider.enabled ? _corpseCollider.ClosestPoint(point) : CorpsePosition;

        /// <summary>서버 — 시체를 <paramref name="carrier"/> 의 입 안으로 넣는다(숨김). 바닥에 있을 때만.</summary>
        public bool ServerPickUpCorpse(ulong carrier)
        {
            if (!IsServer || _corpse == null || IsCorpseCarried || carrier == NoCorpseCarrier)
                return false;
            // 서버의 일어서는(들리는) 연출 중에도 물 수 있게 한다 — 그 연출은 여기서 끝낸다.
            _corpseLiftRemaining = 0f;
            if (_corpseBody != null)
            {
                // 키네마틱 몸에 속도를 쓰면 경고가 난다(쓰러지는 연출 중) — 물리 몸일 때만 멈춘다.
                if (!_corpseBody.isKinematic)
                {
                    _corpseBody.linearVelocity = Vector3.zero;
                    _corpseBody.angularVelocity = Vector3.zero;
                }
                _corpseBody.isKinematic = true;
            }
            _corpseCarrier.Value = carrier;
            ApplyCorpseCarried(true);
            return true;
        }

        /// <summary>서버 — 입 안 시체를 <paramref name="position"/> 에 뱉어 놓는다(물리로 굴러 멈춘다).</summary>
        public void ServerDropCorpse(Vector3 position, Vector3 velocity)
        {
            if (!IsServer || _corpse == null || !IsCorpseCarried)
                return;
            Quaternion rotation = Quaternion.Euler(90f, _corpse.transform.eulerAngles.y, 0f);
            _corpse.transform.SetPositionAndRotation(position, rotation);
            _corpsePosition.Value = position;
            _corpseRotation.Value = rotation;
            if (_corpseBody != null)
            {
                _corpseBody.position = position;
                _corpseBody.rotation = rotation;
                _corpseBody.isKinematic = false;
                _corpseBody.linearVelocity = velocity;
                _corpseBody.angularVelocity = Vector3.zero;
            }
            _corpseCarrier.Value = NoCorpseCarrier;
            ApplyCorpseCarried(false);
        }

        private void HandleCorpseCarrierChanged(ulong previous, ulong current)
        {
            if (IsServer)
                return;
            bool carried = current != NoCorpseCarrier;
            // 뱉어진 시체는 옛 자리에서 날아오지 않고 새 자리에 바로 나타난다.
            if (!carried && _corpse != null)
                _corpse.transform.SetPositionAndRotation(_corpsePosition.Value, _corpseRotation.Value);
            ApplyCorpseCarried(carried);
        }

        private void ApplyCorpseCarried(bool carried)
        {
            if (_corpse == null)
                return;
            foreach (Renderer renderer in _corpse.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = !carried;
            if (_corpseCollider != null)
                _corpseCollider.enabled = !carried;
        }

        public void CaptureStageState(ref StageRecoverySnapshot.PlayerState snapshot)
        {
            snapshot.CorpsePosition = _corpse != null ? _corpse.transform.position : _corpsePosition.Value;
            snapshot.CorpseRotation = _corpse != null ? _corpse.transform.rotation : _corpseRotation.Value;
            snapshot.CorpseVelocity = _corpseBody != null ? _corpseBody.linearVelocity : Vector3.zero;
            snapshot.CorpseAngularVelocity = _corpseBody != null ? _corpseBody.angularVelocity : Vector3.zero;
            snapshot.CorpseWitnessId = _corpseWitnessId;
        }

        public void ServerRestoreStageState(StageRecoverySnapshot.PlayerState snapshot)
        {
            if (!IsServer || !IsSpawned)
                return;
            _corpsePosition.Value = snapshot.CorpsePosition;
            _corpseRotation.Value = snapshot.CorpseRotation;
            if (snapshot.Alive)
            {
                DestroyCorpse();
                return;
            }
            if (_corpse == null)
                CreateCorpse();
            if (_corpse == null)
                return;
            _corpseWitnessId = snapshot.CorpseWitnessId;
            _corpse.transform.SetPositionAndRotation(snapshot.CorpsePosition, snapshot.CorpseRotation);
            _corpseLiftRemaining = 0f;
            _corpseBody.isKinematic = false;
            _corpseBody.position = snapshot.CorpsePosition;
            _corpseBody.rotation = snapshot.CorpseRotation;
            _corpseBody.linearVelocity = snapshot.CorpseVelocity;
            _corpseBody.angularVelocity = snapshot.CorpseAngularVelocity;
        }

        public static bool TryGetCorpseOwner(Collider collider, out PlayerVisuals owner)
        {
            return CorpseOwners.TryGetValue(collider, out owner) && owner != null && owner.HasCorpse;
        }

        public override void OnNetworkSpawn()
        {
            _sanity = GetComponent<SanityNetworkState>();
            _settings = GetComponent<SpectatorController>()?.Settings;
            _controller = GetComponent<CharacterController>();
            Services.TryGet(out _sceneFlow);

            if (_sanity == null || _settings == null || _bodyRenderers == null
                || _bodyRenderers.Length == 0 || _bodyRenderers[0] == null)
            {
                Debug.LogError($"{nameof(PlayerVisuals)}: 시체 생성에 필요한 참조가 없습니다.", this);
                enabled = false;
                return;
            }

            _sanity.AliveStateChanged += HandleAliveChanged;
            _corpseCarrier.OnValueChanged += HandleCorpseCarrierChanged;
            if (_sceneFlow != null)
                _sceneFlow.SceneChanged += HandleSceneChanged;

            if (IsOwner)
            {
                PlayerLook look = GetComponent<PlayerLook>();
                _ownerCamera = look != null ? look.PlayerCamera : null;
                if (_ownerCamera == null)
                    Debug.LogError($"{nameof(PlayerVisuals)}: 로컬 몸을 가릴 PlayerCamera가 없습니다.", this);
                else
                {
                    RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
                    RenderPipelineManager.endCameraRendering += HandleEndCameraRendering;
                    _cameraRenderSubscribed = true;
                }

#if UNITY_EDITOR
                // Scene 뷰에서는 자기 몸의 애니메이션을 검사할 수 있어야 한다.
                if (_corpseModel != null)
                {
                    _ownerAnimator = _corpseModel.GetComponent<Animator>();
                    if (_ownerAnimator != null)
                    {
                        _ownerAnimatorCullingMode = _ownerAnimator.cullingMode;
                        _ownerAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    }
                }
#endif
            }

            ApplyAliveState(_sanity.HasSanity);
        }

        public override void OnNetworkDespawn()
        {
            if (_cameraRenderSubscribed)
            {
                RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
                RenderPipelineManager.endCameraRendering -= HandleEndCameraRendering;
                RestoreOwnerBodyRendering();
                _cameraRenderSubscribed = false;
                _ownerCamera = null;
            }
#if UNITY_EDITOR
            if (_ownerAnimator != null)
            {
                _ownerAnimator.cullingMode = _ownerAnimatorCullingMode;
                _ownerAnimator = null;
            }
#endif

            if (_sanity != null)
                _sanity.AliveStateChanged -= HandleAliveChanged;
            _corpseCarrier.OnValueChanged -= HandleCorpseCarrierChanged;
            if (_sceneFlow != null)
                _sceneFlow.SceneChanged -= HandleSceneChanged;
            _sanity = null;
            _sceneFlow = null;
            DestroyCorpse();
        }

        private void HandleSceneChanged(SceneId scene)
        {
            if (!scene.IsStage())
                DestroyCorpse();
        }

        private void HandleAliveChanged(bool alive)
        {
            ApplyAliveState(alive);
        }

        private void ApplyAliveState(bool alive)
        {
            if (_controller != null)
                _controller.enabled = alive;

            bool showBody = alive && (!IsOwner || _cameraRenderSubscribed);
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null)
                    _bodyRenderers[i].enabled = showBody;
            }

            if (alive)
                DestroyCorpse();
            else
                CreateCorpse();
        }

        private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _ownerCamera)
                return;

            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null)
                    _bodyRenderers[i].forceRenderingOff = true;
            }
        }

        private void HandleEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _ownerCamera)
                RestoreOwnerBodyRendering();
        }

        private void RestoreOwnerBodyRendering()
        {
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null)
                    _bodyRenderers[i].forceRenderingOff = false;
            }
        }

        private void CreateCorpse()
        {
            if (_corpse != null)
                return;

            Vector3 position = transform.position + Vector3.up * 0.45f;
            Quaternion rotation = transform.rotation * Quaternion.Euler(90f, 0f, 0f);
            if (IsServer)
            {
                _corpseWitnessId = 0xC000000000000000UL
                    | (NetworkObjectId << 16) | (++_corpseGeneration & 0xFFFFUL);
                _corpsePosition.Value = position;
                _corpseRotation.Value = rotation;
            }
            else if (_corpsePosition.Value != Vector3.zero)
            {
                position = _corpsePosition.Value;
                rotation = _corpseRotation.Value;
            }

            // 루트는 캡슐 중심에 두고(물리·목격 판정이 이 점을 쓴다) 몸 모양은 자식으로 복제한다.
            _corpse = new GameObject($"Corpse_{OwnerClientId}");
            // 가구와 같은 레이어 — 가구와 같은 충돌·시야·청소·귀신 판정을 받는다.
            if (GameLayers.Furniture >= 0)
                _corpse.layer = GameLayers.Furniture;
            _corpse.transform.SetPositionAndRotation(position, rotation);
            CreateCorpseVisual(_corpse.transform);

            CapsuleCollider collider = _corpse.AddComponent<CapsuleCollider>();
            collider.height = _settings.CorpseHeight;
            collider.radius = _settings.CorpseRadius;
            _corpseCollider = collider;
            CorpseOwners.Add(collider, this);

            _corpseBody = _corpse.AddComponent<Rigidbody>();
            _corpseBody.mass = _settings.CorpseMass;
            if (IsServer)
            {
                // 밀려난 시체가 얇은 벽을 뚫지 않게 하고, 굴러 멈추게 한다(가구 프리팹 값과 같다).
                _corpseBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                _corpseBody.angularDamping = 0.5f;
            }
            _corpseLiftStart = position;
            _corpseLiftRemaining = IsServer ? _settings.DeathSequenceSeconds * 0.5f : 0f;
            _corpseBody.isKinematic = !IsServer || _corpseLiftRemaining > 0f;
            // 늦게 들어온 피어: 이미 누군가의 입 안에 있는 시체면 숨긴 채로 만든다.
            if (IsCorpseCarried)
                ApplyCorpseCarried(true);
        }

        private GameObject CreateCorpseVisual(Transform corpseRoot)
        {
            bool hasModel = _corpseModel != null;
            GameObject source = hasModel ? _corpseModel.gameObject : _bodyRenderers[0].gameObject;
            GameObject visual = Instantiate(source, corpseRoot);
            visual.name = source.name;
            visual.SetActive(true);

            // 모델은 발밑 피벗이라 캡슐 중심에서 절반 높이만큼 내린다. 예전 캡슐 몸은 중심 피벗이다.
            visual.transform.SetLocalPositionAndRotation(
                hasModel ? Vector3.down * (_settings.CorpseHeight * 0.5f) : Vector3.zero,
                Quaternion.identity);

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                renderers[i].enabled = true;

            // 소유자 쪽 몸은 렌더러가 꺼져 Animator 가 한 번도 평가되지 않았을 수 있다. 모든 피어가 같은
            // 자세로 눕도록 기본 상태 첫 프레임으로 되감아 평가한 뒤 멈춘다.
            Animator animator = visual.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                if (animator.runtimeAnimatorController != null)
                {
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    animator.Rebind();
                    animator.Update(0f);
                }

                animator.enabled = false;
            }

            return visual;
        }

        private void DestroyCorpse()
        {
            if (IsServer && IsSpawned && _corpseCarrier.Value != NoCorpseCarrier)
                _corpseCarrier.Value = NoCorpseCarrier;
            if (!ReferenceEquals(_corpseCollider, null))
                CorpseOwners.Remove(_corpseCollider);
            _corpseCollider = null;
            if (_corpse != null)
                Destroy(_corpse);
            _corpse = null;
            _corpseBody = null;
            _corpseLiftRemaining = 0f;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || _corpseBody == null || IsCorpseCarried)
                return;

            if (_corpseLiftRemaining > 0f)
            {
                float duration = _settings.DeathSequenceSeconds * 0.5f;
                _corpseLiftRemaining = Mathf.Max(0f,
                    _corpseLiftRemaining - Time.fixedDeltaTime);
                float progress = duration > 0f ? 1f - _corpseLiftRemaining / duration : 1f;
                _corpseBody.MovePosition(_corpseLiftStart
                    + Vector3.up * (_settings.CorpseLiftHeight * progress));
                if (_corpseLiftRemaining <= 0f)
                    _corpseBody.isKinematic = false;
            }

            Vector3 position = _corpseBody.position;
            Quaternion rotation = _corpseBody.rotation;
            if ((position - _corpsePosition.Value).sqrMagnitude > 0.0001f)
                _corpsePosition.Value = position;
            if (Quaternion.Angle(rotation, _corpseRotation.Value) > 0.5f)
                _corpseRotation.Value = rotation;
        }

        private void LateUpdate()
        {
            if (!IsSpawned || IsServer || _corpse == null)
                return;

            _corpse.transform.SetPositionAndRotation(
                Vector3.Lerp(_corpse.transform.position, _corpsePosition.Value, 0.5f),
                Quaternion.Slerp(_corpse.transform.rotation, _corpseRotation.Value, 0.5f));
        }
    }

}
