using System;
using Unity.Netcode;
using Unity.Netcode.Components;
using GhostHunter.Core;
using GhostHunter.Core.Scenes;
using GhostHunter.Gameplay.Furniture;
using GhostHunter.Gameplay.Loot;
using GhostHunter.Gameplay.Recovery;
using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : NetworkBehaviour
    {
        private const int StandOverlapCapacity = 8;

        [SerializeField] private PlayerMoveSettings _settings;
        [SerializeField] private PlayerInputReader _input;
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private Transform _visualBody;

        private readonly NetworkVariable<bool> _isCrouching = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        // 엎드리기는 웅크리기와 같은 소유자 권위 패턴이다(ADR-0008 이동 예외의 연장). 서버(귀신)가
        // 침대 밑 은신 판정에 이 값을 읽으므로 Everyone 읽기로 복제한다 — IsBurrowed 와 동일.
        private readonly NetworkVariable<bool> _isProne = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        // 같은 예외의 연장. 자세(웅크리기·엎드리기)뿐 아니라 굴착 중 CameraHeightOverride 까지
        // 최종적으로 적용된 카메라 로컬 높이 하나를 복제한다 — 관전 시스템(spectator-system.md)이
        // 자세·굴착 단계를 각각 재계산하지 않고 이 값 하나로 생존자 눈높이를 재현한다.
        private readonly NetworkVariable<float> _networkCameraHeight = new(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        // 점프할 때마다 소유자가 1씩 올린다(ADR-0008 이동 예외의 연장). 서버(인커 귀신의 "DON'T JUMP" 명령,
        // project/ghost-inker.md)가 값이 바뀐 것으로 점프를 안다 — 위치 표본으로 추정하면 계단·리프트와 헷갈린다.
        private readonly NetworkVariable<int> _jumpCount = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private readonly Collider[] _standOverlapResults = new Collider[StandOverlapCapacity];
        private readonly MoveSpeedModifierStack _speedModifiers = new();

        private CharacterController _controller;
        private PlatformCarry _platformCarry;
        private DragTether _dragTether;

        // 지금 카메라 피벗 로컬 위치에 얹혀 있는 리프트 보정(자세 높이 상태와 분리해 둔다).
        private Vector3 _appliedPlatformOffset;
        private PlayerStamina _stamina;
        private PlayerMouth _mouth;
        private ISceneFlow _sceneFlow;
        private bool _sprinting;
        private float _verticalVelocity;
        private Vector3 _knockbackVelocity;
        private Vector3 _standingBodyPosition;
        private Vector3 _standingBodyScale;
        private Quaternion _standingBodyRotation = Quaternion.identity;

        // 밀쳐졌을 때 3인칭 몸(RemoteBody)이 밀린 방향으로 확 젖혀졌다가 탄성 복귀하는 시각 반동.
        private const float ShoveRecoilDuration = 0.36f;
        private bool _shoveRecoilActive;
        private float _shoveRecoilElapsed;
        private float _shoveRecoilIntensity = 1f;
        private Vector3 _shoveRecoilAxis = Vector3.right;

        /// <summary>테스트·진단용 — 3인칭 밀치기 피격 몸 반동이 재생 중인가.</summary>
        public bool HasActiveShoveRecoil => _shoveRecoilActive;

        /// <summary>
        /// 로컬 소유 플레이어가 밀치기·배트 넉백을 받기 직전에 발생한다.
        /// 카지노 착석처럼 넉백으로 강제 이탈해야 하는 시스템이 <see cref="MovementLocked"/> 검사 전에
        /// 착석을 해제하고 자리를 비켜 줄 수 있게 한다(굴착 등 일반 잠금은 구독하지 않는다).
        /// </summary>
        public static event Action<PlayerMotor> LocalKnockbackIncoming;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LocalKnockbackIncoming = null;
        }

        /// <summary>
        /// 넉백과 함께 도착하는 피격 연출(카메라 펀치·몸 반동)이 <see cref="KnockbackRpc"/> 보다 먼저
        /// 도착했을 때도 카지노 착석 해제와 <c>LookLocked</c> 복구가 선행되도록 알린다.
        /// </summary>
        internal void NotifyLocalKnockbackIncoming()
        {
            if (IsOwner)
                LocalKnockbackIncoming?.Invoke(this);
        }

        public bool IsCrouching => _isCrouching.Value;

        /// <summary>이번 세션에서 점프한 횟수(소유자 권위, 복제). 서버는 값이 바뀌면 점프로 본다.</summary>
        public int JumpCount => _jumpCount.Value;

        /// <summary>엎드려 있는가. 귀신의 소리 탐지와 침대 밑 은신 판정이 읽는다.</summary>
        public bool IsProne => _isProne.Value;

        /// <summary>두 자세 bool 에서 정한 현재 자세 — 엎드리기 &gt; 웅크리기 &gt; 서기.</summary>
        public PlayerStance Stance => PlayerPosture.Resolve(_isProne.Value, _isCrouching.Value);

        /// <summary>
        /// true인 동안 입력 기반 이동(<see cref="TickMovement"/>)을 완전히 건너뛴다.
        /// 굴착 스킬(<see cref="MoleBurrowController"/>)이 땅속에 있는 동안 자세만 유지하고
        /// 제자리에 얼어붙게 하는 용도 — CharacterController.Move 를 아예 호출하지 않으므로
        /// 중력도 쌓이지 않는다.
        /// </summary>
        public bool MovementLocked { get; set; }

        /// <summary>
        /// 출처별 이동 속도 배율을 건다. 자세·달리기로 정해진 속도에 곱해지며, 같은 출처를 다시 걸면
        /// 덮어쓴다. 굴착 스킬이 매몰 중 가속에 쓴다.
        /// </summary>
        public void SetSpeedModifier(SpeedModifierSource source, float multiplier)
            => _speedModifiers.Set(source, multiplier);

        /// <summary>출처의 이동 속도 배율을 걷어 낸다(1로 되돌린다).</summary>
        public void ClearSpeedModifier(SpeedModifierSource source)
            => _speedModifiers.Clear(source);

        /// <summary>굴착 상태 프리팹(RemoteBody)을 소유자별로 재사용하기 위한 참조.</summary>
        public Transform VisualBody => _visualBody;

        /// <summary>
        /// null이 아니면 <see cref="ApplyPosture"/> 가 웅크리기 자세 대신 이 값을 카메라 목표
        /// 높이로 쓴다. 굴착 스킬이 "바닥보다 살짝 높게" 시야를 낮출 때 쓴다 — 전환은 웅크리기와
        /// 같은 <see cref="PlayerMoveSettings.PostureTransitionSpeed"/> 로 부드럽게 이어진다.
        /// </summary>
        public float? CameraHeightOverride { get; set; }

        /// <summary>
        /// 현재 적용된 카메라 로컬 높이(자세 + <see cref="CameraHeightOverride"/> 반영, 부드러운
        /// 전환 중간값 포함). 소유자는 로컬 값을, 원격에서는 복제된 값을 읽는다 — 관전 시스템이
        /// 대상 생존자의 눈높이를 재현할 때 쓴다.
        /// </summary>
        public float CameraLocalHeight => IsOwner
            ? (_cameraPivot != null ? _cameraPivot.localPosition.y - _appliedPlatformOffset.y : 0f)
            : _networkCameraHeight.Value;

        public void ServerRestoreStageState(StageRecoverySnapshot.PlayerState snapshot)
        {
            if (!IsServer || !IsSpawned)
                return;
            RestoreStageStateRpc(snapshot.Position, snapshot.Rotation,
                snapshot.Crouching, snapshot.Prone);
        }

        /// <summary>서버가 플레이어를 옮긴다(부활 의식 — 소환진 중앙). 이동은 소유자 권위라 소유자가 적용한다.</summary>
        public void ServerTeleport(Vector3 position, Quaternion rotation)
        {
            if (IsServer && IsSpawned)
                TeleportRpc(position, rotation);
        }

        /// <summary>
        /// 서버가 다른 플레이어에게 밀쳐진 속도를 알린다(맨손 밀치기 → throw-system.md §6). 이동은 소유자 권위(ADR-0008)라
        /// 서버는 의도만 보내고 실제 이동은 소유자가 <see cref="TickMovement"/> 에서 적용한다.
        /// </summary>
        public void ServerKnockback(Vector3 velocity)
        {
            if (IsServer && IsSpawned)
                KnockbackRpc(velocity);
        }

        [Rpc(SendTo.Owner)]
        private void KnockbackRpc(Vector3 velocity)
        {
            if (!IsOwner || !PlayerShoveRules.IsFinite(velocity))
                return;

            LocalKnockbackIncoming?.Invoke(this);
            if (MovementLocked)
                return;

            _knockbackVelocity = new Vector3(velocity.x, 0f, velocity.z);
            // 위로 받은 속도는 이미 떠 있는 속도를 깎지 않게 큰 쪽만 취한다.
            if (velocity.y > 0f)
                _verticalVelocity = Mathf.Max(_verticalVelocity, velocity.y);
        }

        [Rpc(SendTo.Owner)]
        private void TeleportRpc(Vector3 position, Quaternion rotation)
        {
            if (!IsOwner)
                return;
            bool wasEnabled = _controller.enabled;
            _controller.enabled = false;
            NetworkTransform networkTransform = GetComponent<NetworkTransform>();
            if (networkTransform != null && networkTransform.IsSpawned)
                networkTransform.Teleport(position, rotation, transform.localScale);
            else
                transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = wasEnabled;
            _verticalVelocity = 0f;
            _knockbackVelocity = Vector3.zero;
            _dragTether.Reset();
        }

        [Rpc(SendTo.Owner)]
        private void RestoreStageStateRpc(Vector3 position, Quaternion rotation,
            bool crouching, bool prone)
        {
            if (!IsOwner)
                return;
            bool wasEnabled = _controller.enabled;
            _controller.enabled = false;
            NetworkTransform networkTransform = GetComponent<NetworkTransform>();
            if (networkTransform != null && networkTransform.IsSpawned)
                networkTransform.Teleport(position, rotation, transform.localScale);
            else
                transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = wasEnabled;
            _isCrouching.Value = crouching;
            _isProne.Value = prone;
            _verticalVelocity = 0f;
            _knockbackVelocity = Vector3.zero;
            _dragTether.Reset();
            ApplyPosture(0f, true);
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _platformCarry = new PlatformCarry();
            _dragTether = new DragTether();
            TryGetComponent(out _stamina);
            TryGetComponent(out _mouth);
            Services.TryGet(out _sceneFlow);

            if (_visualBody != null)
            {
                _standingBodyPosition = _visualBody.localPosition;
                _standingBodyScale = _visualBody.localScale;
                _standingBodyRotation = _visualBody.localRotation;
            }
        }

        /// <summary>
        /// 모든 피어에서 재생하는 3인칭 밀치기 피격 반동. 밀린 방향으로 상체가 확 젖혀지고
        /// 짧은 스쿼시-스트레치를 거쳐 탄성 있게 복귀한다(네트워크 위치는 건드리지 않는다).
        /// </summary>
        public void TriggerShoveBodyRecoil(Vector3 worldDirection, float intensity = 1f)
        {
            Vector3 localDir = transform.InverseTransformDirection(worldDirection);
            localDir.y = 0f;
            if (localDir.sqrMagnitude < 1e-6f)
                localDir = Vector3.forward;
            else
                localDir.Normalize();

            _shoveRecoilAxis = Vector3.Cross(Vector3.up, localDir).normalized;
            _shoveRecoilIntensity = Mathf.Clamp(intensity, 0.5f, 2f);
            _shoveRecoilElapsed = 0f;
            _shoveRecoilActive = true;
        }

        public override void OnNetworkSpawn()
        {
            _shoveRecoilActive = false;
            _shoveRecoilElapsed = 0f;
            if (IsOwner)
            {
                _isCrouching.Value = false;
                _isProne.Value = false;
            }

            ApplyPosture(0f, true);
        }

        /// <summary>
        /// 물리 코드지만 FixedUpdate 가 아니라 Update 에서 돈다.
        ///
        /// <see cref="CharacterController"/>는 Rigidbody 가 아니라 즉시 반영되는 스윕 이동이라
        /// 물리 스텝에 묶을 이유가 없다. 반대로 FixedUpdate(기본 50Hz)에 두면 프레임마다
        /// 그려지는 카메라(플레이어의 자식)가 물리 스텝 단위로만 움직여서, 화면 주사율이
        /// 50Hz 의 배수가 아닐 때 프레임 드랍처럼 보이는 미세한 떨림이 생긴다.
        /// 가구 <see cref="Rigidbody"/> 물리는 그대로 FixedUpdate 에 남는다.
        /// </summary>
        private void Update()
        {
            if (!IsSpawned || _settings == null || !_controller.enabled)
                return;

            // 정산 음성을 위해 플레이어가 남아 있어도 이전 씬의 바닥은 사라진다.
            // 로딩·정산 중에는 이동과 중력을 멈추고 낙하 속도를 누적하지 않는다.
            if (_sceneFlow != null && (_sceneFlow.IsLoading || _sceneFlow.Current == SceneId.Result))
            {
                _verticalVelocity = 0f;
                _knockbackVelocity = Vector3.zero;
                _dragTether.Reset();
                // 스태미나는 이 구간에서 진행하지 않으니 반복되는 헐떡임만 끊는다.
                if (_stamina != null)
                    _stamina.StopBreathing();
                return;
            }

            float deltaTime = Time.deltaTime;
            if (IsOwner)
            {
                if (_input == null)
                    return;

                if (!MovementLocked)
                {
                    UpdatePostureRequest();
                    TickMovement(deltaTime);
                }
                else
                {
                    _knockbackVelocity = Vector3.zero;
                    _sprinting = false;
                    // 움직이지 않는 동안에는 발판을 따라가지 않으므로 낡은 시각 보정도 버린다.
                    _platformCarry.Reset();
                }

                // 이동이 잠겨 있어도 회복은 계속된다.
                if (_stamina != null)
                    _stamina.Tick(deltaTime, _sprinting);
            }

            ApplyPosture(deltaTime, false);
        }

        private void UpdatePostureRequest()
        {
            // 엎드리기(Z 토글)가 웅크리기보다 우선한다. 엎드린 상태에서 일어서려면 목표 자세
            // 높이만큼 머리 위 공간이 있어야 한다 — 침대 밑에서는 기어 나와야 일어설 수 있다.
            if (_input.PronePressedThisFrame)
            {
                if (_isProne.Value)
                {
                    float targetHeight = _input.CrouchHeld
                        ? _settings.CrouchHeight
                        : _settings.StandingHeight;
                    if (CanOccupyHeight(targetHeight))
                    {
                        _isProne.Value = false;
                        _isCrouching.Value = _input.CrouchHeld;
                    }
                }
                else
                {
                    _isProne.Value = true;
                    _isCrouching.Value = false;
                }

                return;
            }

            if (_isProne.Value)
                return;

            if (_input.CrouchHeld)
            {
                if (!_isCrouching.Value)
                    _isCrouching.Value = true;
                return;
            }

            if (_isCrouching.Value && CanOccupyHeight(_settings.StandingHeight))
                _isCrouching.Value = false;
        }

        private void TickMovement(float deltaTime)
        {
            bool grounded = _controller.isGrounded;
            if (grounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;

            // 엎드린 채로는 점프하지 않는다 — 입력은 소모해 일어선 직후 튀지 않게 한다.
            if (grounded && _input.ConsumeJump() && !IsProne)
            {
                _verticalVelocity = Mathf.Sqrt(_settings.JumpHeight * -2f * _settings.Gravity);
                if (IsSpawned && IsOwner)
                    _jumpCount.Value++;
            }

            _verticalVelocity += _settings.Gravity * deltaTime;

            Vector2 input = Vector2.ClampMagnitude(_input.Move, 1f);
            Vector3 planar = transform.right * input.x + transform.forward * input.y;
            float control = grounded ? 1f : _settings.AirControl;
            _sprinting = IsSprinting(input);
            if (_stamina != null)
                _speedModifiers.Set(SpeedModifierSource.Stamina, _stamina.SpeedMultiplier);
            float moveSpeed = ResolveMoveSpeed(_sprinting);
            Vector3 velocity = planar * (moveSpeed * control);

            // 밀쳐진 속도는 입력 이동에 더해지고, 땅/공중 감속으로 줄어든다. 걸어서 맞서면 덜 밀리는 정도다.
            velocity += _knockbackVelocity;
            _knockbackVelocity = PlayerShoveRules.DecayKnockback(
                _knockbackVelocity,
                grounded ? _settings.KnockbackGroundDeceleration : _settings.KnockbackAirDeceleration,
                deltaTime);

            velocity.y = _verticalVelocity;
            Vector3 displacement = velocity * deltaTime;

            // 입에 문 큰 가구가 있으면 가구의 물리(벽 막힘·관성·낙하·충격)가 플레이어 이동에도 반작용을 준다.
            if (_mouth != null && _mouth.Settings != null && _mouth.TryGetDraggedFurniture(out FurnitureGrabTarget dragged))
            {
                _dragTether.Apply(
                    transform.position,
                    _mouth.MouthOffset,
                    dragged,
                    _mouth.Settings,
                    grounded,
                    deltaTime,
                    DragNetworkLeadSeconds(),
                    ref displacement,
                    ref _verticalVelocity);
            }
            else
            {
                _dragTether.Reset();
            }

            // 리프트 승강 발판 위에 서 있으면 발판이 이번 프레임 움직인 만큼 같이 옮겨진다(lift-system.md §6.2).
            // 싣고 가는 이동과 입력·중력 이동의 순서는 PlatformCarry.Move 가 정한다.
            _platformCarry.Move(_controller, displacement, grounded);
        }

        private float DragNetworkLeadSeconds()
        {
            if (IsServer || NetworkManager == null || NetworkManager.NetworkConfig == null)
                return 0f;
            NetworkTransport transport = NetworkManager.NetworkConfig.NetworkTransport;
            if (transport == null)
                return 0f;
            return transport.GetCurrentRtt(NetworkManager.ServerClientId) * 0.001f;
        }

        /// <summary>
        /// 달리고 있는가 — 달리기 키를 누르고, 서 있고, 실제로 움직이고, 스태미나가 남아 있을 때만이다.
        /// 제자리에서 키만 누르거나 탈진했으면 스태미나를 쓰지 않고 속도도 오르지 않는다.
        /// </summary>
        private bool IsSprinting(Vector2 moveInput)
        {
            return _input.SprintHeld
                && moveInput.sqrMagnitude > 0.0001f
                && Stance == PlayerStance.Standing
                && (_stamina == null || _stamina.CanSprint);
        }

        /// <summary>엎드리기 > 웅크리기 > 달리기 > 걷기 순으로 이동 속도를 정하고, 출처별 배율을 곱한다.</summary>
        private float ResolveMoveSpeed(bool sprinting)
        {
            return PlayerPosture.MoveSpeed(Stance, sprinting, _settings) * _speedModifiers.Multiplier;
        }

        /// <summary>월드 변위를 카메라 피벗 부모 기준의 로컬 변위로 바꾼다(피벗 <c>localPosition</c> 에 더할 수 있게).</summary>
        private Vector3 ToCameraParentLocal(Vector3 worldOffset)
        {
            if (worldOffset == Vector3.zero)
                return Vector3.zero;

            Transform parent = _cameraPivot != null ? _cameraPivot.parent : null;
            return parent != null ? parent.InverseTransformVector(worldOffset) : worldOffset;
        }

        private void ApplyPosture(float deltaTime, bool immediate)
        {
            PlayerStance stance = Stance;
            float targetHeight = PlayerPosture.CapsuleHeight(stance, _settings);
            float targetCameraHeight = CameraHeightOverride
                ?? PlayerPosture.CameraHeight(stance, _settings);

            float height = immediate
                ? targetHeight
                : Mathf.MoveTowards(
                    _controller.height,
                    targetHeight,
                    _settings.PostureTransitionSpeed * deltaTime);
            _controller.height = height;

            Vector3 center = _controller.center;
            center.y = height * 0.5f;
            _controller.center = center;

            if (_cameraPivot != null)
            {
                // 지난 프레임에 얹은 발판 보정은 빼고 순수 자세 높이만 보간한다 — 보정이 상태에 쌓이거나 복제되지 않게.
                Vector3 cameraPosition = _cameraPivot.localPosition - _appliedPlatformOffset;
                cameraPosition.y = immediate
                    ? targetCameraHeight
                    : Mathf.MoveTowards(
                        cameraPosition.y,
                        targetCameraHeight,
                        _settings.PostureTransitionSpeed * deltaTime);

                if (IsOwner)
                    _networkCameraHeight.Value = cameraPosition.y;

                // 리프트에 타고 있으면 물리 스텝마다 뛰는 콜라이더 대신 보간된 발판을 따라 보이게 눈을 옮긴다(PlatformCarry).
                Vector3 platformOffset = IsOwner ? ToCameraParentLocal(_platformCarry.VisualOffset) : Vector3.zero;
                _cameraPivot.localPosition = cameraPosition + platformOffset;
                _appliedPlatformOffset = platformOffset;
            }

            if (_visualBody == null)
                return;

            float heightRatio = _settings.StandingHeight > 0f
                ? height / _settings.StandingHeight
                : 1f;
            Vector3 bodyPosition = _standingBodyPosition;
            bodyPosition.y *= heightRatio;
            _visualBody.localPosition = bodyPosition;

            Vector3 bodyScale = _standingBodyScale;
            bodyScale.y *= heightRatio;

            if (_shoveRecoilActive)
            {
                _shoveRecoilElapsed += deltaTime;
                if (_shoveRecoilElapsed >= ShoveRecoilDuration)
                {
                    _shoveRecoilActive = false;
                    _visualBody.localRotation = _standingBodyRotation;
                    _visualBody.localScale = bodyScale;
                }
                else
                {
                    float t = _shoveRecoilElapsed;
                    float attack = Mathf.Clamp01(t / 0.045f);
                    float damped = Mathf.Exp(-7.5f * t) * Mathf.Cos(t * 17.5f);
                    float tiltDegrees = 24f * _shoveRecoilIntensity * attack * damped;
                    _visualBody.localRotation = _standingBodyRotation * Quaternion.AngleAxis(tiltDegrees, _shoveRecoilAxis);

                    float squash = attack * Mathf.Exp(-13f * t) * _shoveRecoilIntensity;
                    bodyScale.y *= 1f - 0.11f * squash;
                    bodyScale.x *= 1f + 0.09f * squash;
                    bodyScale.z *= 1f + 0.09f * squash;
                    _visualBody.localScale = bodyScale;
                }
            }
            else
            {
                if (immediate)
                    _visualBody.localRotation = _standingBodyRotation;
                _visualBody.localScale = bodyScale;
            }
        }

        /// <summary>주어진 캡슐 높이로 몸을 세울 만한 공간이 머리 위에 있는가.
        /// 엎드리기·웅크리기에서 자세를 올릴 때 천장·침대 슬랫에 막히는지 검사한다.</summary>
        private bool CanOccupyHeight(float targetHeight)
        {
            float radius = Mathf.Max(0.01f, _controller.radius);
            float halfHeight = Mathf.Max(targetHeight * 0.5f, radius);
            Vector3 localCenter = _controller.center;
            localCenter.y = halfHeight;
            Vector3 worldCenter = transform.TransformPoint(localCenter);
            Vector3 axis = transform.up * Mathf.Max(0f, halfHeight - radius);

            int count = Physics.OverlapCapsuleNonAlloc(
                worldCenter - axis,
                worldCenter + axis,
                radius,
                _standOverlapResults,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hit = _standOverlapResults[i];
                if (hit == null || hit.transform == transform || hit.transform.IsChildOf(transform))
                    continue;

                return false;
            }

            return true;
        }

        /// <summary>
        /// 굴착 종료 시 수직 속도를 강제로 지정한다(§5.4 튀어오름). 이후 프레임의
        /// <see cref="TickMovement"/> 가 기존 중력 가속을 그대로 얹어 포물선을 그린다 —
        /// 점프와 같은 공식(<c>Mathf.Sqrt(height * -2 * gravity)</c>)을 재사용한다.
        /// </summary>
        public void ApplyVerticalLaunch(float verticalSpeed)
        {
            _verticalVelocity = verticalSpeed;
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            bool wasEnabled = _controller.enabled;
            _controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = wasEnabled;
            _verticalVelocity = 0f;
            _knockbackVelocity = Vector3.zero;
            _shoveRecoilActive = false;
            _shoveRecoilElapsed = 0f;
            if (_visualBody != null)
                _visualBody.localRotation = _standingBodyRotation;
            _platformCarry.Reset();
            _dragTether.Reset();
        }
    }
}
