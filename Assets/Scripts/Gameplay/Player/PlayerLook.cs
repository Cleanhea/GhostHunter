using GhostHunter.Core;
using GhostHunter.Core.Settings;
using GhostHunter.Gameplay.Sanity;
using Unity.Netcode;
using UnityEngine;

namespace GhostHunter.Gameplay.Player
{
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class PlayerLook : NetworkBehaviour
    {
        [SerializeField] private PlayerMoveSettings _settings;
        [SerializeField] private PlayerInputReader _input;
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private AudioListener _audioListener;

        // Owner 쓰기 + Everyone 읽기 — PlayerMotor의 IsCrouching/IsProne, MoleBurrowController의
        // IsBurrowed와 같은 이동 권위 예외(ADR-0008)의 연장이다. 로컬 피치는 그동안 복제되지
        // 않았지만, 관전 시스템(spectator-system.md)이 생존자의 상하 시선을 재현하려면 필요하다.
        private readonly NetworkVariable<float> _networkPitch = new(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private float _pitch;
        private SanityNetworkState _sanity;
        private IUserSettings _userSettings;

        // 1인칭 밀치기·피격·입 물기 카메라 반동(가산 오프셋 전용, 종료 시 원래 위치·회전·FOV로 정확히 복귀).
        private bool _cameraBaseCaptured;
        private Vector3 _baseCameraLocalPos;
        private Quaternion _baseCameraLocalRot = Quaternion.identity;
        private float _baseCameraFov = 60f;
        private bool _punchActive;
        private Vector3 _punchPos;
        private Vector3 _punchAngles;
        private float _punchFov;
        private float _punchTrauma;
        private float _punchSeed;
        private float _attackRollSign = 1f;

        // 1인칭 입으로 큰 가구 끌기 중 연속 힘주기 스웨이·장력 떨림(종료 시 부드럽게 0으로 복귀).
        private bool _dragCamActive;
        private bool _dragCamWanted;
        private float _dragCamBobPhase;
        private Vector3 _dragCamPos;
        private Vector3 _dragCamAngles;
        private float _dragCamFov;
        private Vector3 _dragCamTargetPos;
        private Vector3 _dragCamTargetAngles;
        private float _dragCamTargetFov;
        private float _dragCamTension;

        public Camera PlayerCamera => _playerCamera;
        public Transform CameraPivot => _cameraPivot;

        /// <summary>테스트·진단용 — 1인칭 밀치기·피격·물기 순간 카메라 반동이 재생 중인가.</summary>
        public bool HasActiveCameraPunch => _punchActive;

        /// <summary>테스트·진단용 — 1인칭 물고 끌기 연속 힘주기 카메라 스웨이가 활성 중인가.</summary>
        public bool HasActiveMouthDragMotion => _dragCamActive;

        /// <summary>true 인 동안 마우스 시점 회전을 건너뛴다(카지노 착석 카메라 전환용).</summary>
        public bool LookLocked { get; set; }

        /// <summary>외부(카지노 착석 복원 등)에서 피치를 즉시 지정한다.</summary>
        public void SetPitchImmediate(float pitchDegrees)
        {
            if (!IsOwner || _cameraPivot == null)
                return;
            float limit = _settings != null ? _settings.PitchLimit : 85f;
            _pitch = Mathf.Clamp(pitchDegrees, -limit, limit);
            _cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            if (IsSpawned)
                _networkPitch.Value = _pitch;
        }

        /// <summary>
        /// 상하 시선(도, 위가 음수). 소유자는 로컬 값을 그대로, 원격에서는 복제된 값을 읽는다 —
        /// 관전 중인 다른 클라이언트의 <see cref="SpectatorController"/>가 이 값으로 카메라 회전을
        /// 재현한다.
        /// </summary>
        public float Pitch => IsOwner ? _pitch : _networkPitch.Value;

        private void Awake()
        {
            CaptureCameraBase();
        }

        /// <summary>밀치기 공격자(1인칭)의 짧은 전진 런지·상향 킥·FOV 펀치를 준다.</summary>
        public void PlayShoveAttackPunch(float scale = 1f)
        {
            if (!IsOwner || _playerCamera == null || LookLocked || scale <= 0f)
                return;

            CaptureCameraBase();
            float clamped = Mathf.Clamp(scale, 0f, 2f);
            _attackRollSign = -_attackRollSign;
            _punchPos += new Vector3(0f, -0.015f, 0.095f) * clamped;
            _punchAngles += new Vector3(-3.2f, 0f, 2.4f * _attackRollSign) * clamped;
            _punchFov = Mathf.Clamp(_punchFov + 3.5f * clamped, -6f, 12f);
            _punchTrauma = Mathf.Clamp01(_punchTrauma + 0.25f * clamped);
            _punchSeed = Time.unscaledTime * 19.3f;
            _punchActive = true;
        }

        /// <summary>밀쳐진 대상(1인칭)에게 밀린 방향에 맞춘 고개 꺾임·기울임·쉐이크·FOV 충격을 준다.</summary>
        public void PlayShoveHitPunch(Vector3 worldDirection, float scale = 1f)
        {
            if (!IsOwner || _playerCamera == null || LookLocked || scale <= 0f)
                return;

            CaptureCameraBase();
            float clamped = Mathf.Clamp(scale, 0f, 2f);
            Vector3 localDir = transform.InverseTransformDirection(worldDirection);
            localDir.y = 0f;
            if (localDir.sqrMagnitude > 1e-6f)
                localDir.Normalize();
            else
                localDir = Vector3.back;

            // 뒤에서 밀리면 고개가 앞으로 숙고(+z → +pitch), 앞에서 밀리면 뒤로 젖혀진다(-z → -pitch).
            float pitchKick = Mathf.Clamp(localDir.z * 6.5f, -6.5f, 6.5f);
            if (Mathf.Abs(pitchKick) < 2.2f)
                pitchKick = -4.2f;
            float rollKick = Mathf.Clamp(-localDir.x * 8.5f, -8.5f, 8.5f);
            if (Mathf.Abs(rollKick) < 2.5f)
                rollKick = (localDir.x >= 0f ? -1f : 1f) * 5.2f;

            _punchPos += (localDir * 0.065f + Vector3.down * 0.03f) * clamped;
            _punchAngles += new Vector3(pitchKick, -localDir.x * 2.2f, rollKick) * clamped;
            _punchFov = Mathf.Clamp(_punchFov + 6.5f * clamped, -6f, 14f);
            _punchTrauma = Mathf.Clamp01(_punchTrauma + 0.58f * clamped);
            _punchSeed = Time.unscaledTime * 27.1f;
            _punchActive = true;
        }

        /// <summary>입으로 물기(F) 순간의 1인칭 턱 런지(앞·아래로 푹 숙여 콱 깨무는 반동).</summary>
        public void PlayMouthBitePunch(bool isDrag, float scale = 1f)
        {
            if (!IsOwner || _playerCamera == null || LookLocked || scale <= 0f)
                return;

            CaptureCameraBase();
            float clamped = Mathf.Clamp(scale, 0f, 2f);
            _attackRollSign = -_attackRollSign;
            if (isDrag)
            {
                _punchPos += new Vector3(0f, -0.042f, 0.074f) * clamped;
                _punchAngles += new Vector3(5.2f, 0f, 1.5f * _attackRollSign) * clamped;
                _punchFov = Mathf.Clamp(_punchFov - 2.6f * clamped, -6f, 12f);
                _punchTrauma = Mathf.Clamp01(_punchTrauma + 0.22f * clamped);
            }
            else
            {
                _punchPos += new Vector3(0f, -0.022f, 0.044f) * clamped;
                _punchAngles += new Vector3(2.6f, 0f, 0.8f * _attackRollSign) * clamped;
                _punchFov = Mathf.Clamp(_punchFov - 1.4f * clamped, -6f, 12f);
                _punchTrauma = Mathf.Clamp01(_punchTrauma + 0.10f * clamped);
            }
            _punchSeed = Time.unscaledTime * 23.7f;
            _punchActive = true;
        }

        /// <summary>뱉기(R)·끌기 놓기·자동 반출 해제 순간의 1인칭 고개 젖힘 반동.</summary>
        public void PlayMouthSpitPunch(bool wasDrag, float scale = 1f)
        {
            if (!IsOwner || _playerCamera == null || LookLocked || scale <= 0f)
                return;

            CaptureCameraBase();
            float clamped = Mathf.Clamp(scale, 0f, 2f);
            float pitchKick = wasDrag ? -2.2f : -3.1f;
            _punchPos += new Vector3(0f, 0.018f, -0.036f) * clamped;
            _punchAngles += new Vector3(pitchKick, 0f, 0f) * clamped;
            _punchFov = Mathf.Clamp(_punchFov + 1.6f * clamped, -6f, 12f);
            _punchTrauma = Mathf.Clamp01(_punchTrauma + 0.08f * clamped);
            _punchSeed = Time.unscaledTime * 31.3f;
            _punchActive = true;
        }

        /// <summary>
        /// 큰 가구를 물고 끄는 동안 매 프레임 갱신하는 1인칭 힘주기 스웨이·장력 떨림·당김 기울임.
        /// 자석처럼 평탄하게 붙지 않고 무거운 가구를 입으로 낑낑 끄는 체감을 만든다.
        /// </summary>
        public void SetMouthDragMotion(
            float moveSpeed,
            float tension,
            Vector3 localPullDirection,
            float weightRatio,
            float scale = 1f)
        {
            if (!IsOwner || _playerCamera == null || LookLocked || scale <= 0f)
            {
                ClearMouthDragMotion();
                return;
            }

            CaptureCameraBase();
            float clamped = Mathf.Clamp(scale, 0f, 2f);
            float moveRatio = Mathf.Clamp01(moveSpeed / 4.2f);
            float t = Mathf.Clamp01(tension);
            float heavy = Mathf.Lerp(0.65f, 1.35f, Mathf.Clamp01(weightRatio));

            _dragCamBobPhase += Time.deltaTime * (2.6f + moveSpeed * 1.65f);
            float bobRoll = Mathf.Sin(_dragCamBobPhase) * (1.25f * moveRatio * heavy);
            float bobPitch = Mathf.Abs(Mathf.Cos(_dragCamBobPhase)) * (0.75f * moveRatio * heavy);
            float bobY = -Mathf.Abs(Mathf.Sin(_dragCamBobPhase)) * (0.014f * moveRatio * heavy);

            // 가구가 당기는 방향 쪽으로 미세하게 쏠리고, 장력이 높을수록 이를 악무는 살짝 좁아진 시야.
            float pullRoll = Mathf.Clamp(-localPullDirection.x * 2.4f, -2.4f, 2.4f) * (0.25f + 0.75f * t);
            float pullPitch = (0.7f + 2.1f * t) * heavy;

            _dragCamTargetPos = new Vector3(
                Mathf.Clamp(localPullDirection.x * 0.014f * t, -0.02f, 0.02f),
                bobY - 0.012f * t,
                -0.016f * t) * clamped;
            _dragCamTargetAngles = new Vector3(bobPitch + pullPitch, 0f, bobRoll + pullRoll) * clamped;
            _dragCamTargetFov = -1.75f * t * clamped;
            _dragCamTension = t * clamped;
            _dragCamWanted = true;
            _dragCamActive = true;
        }

        /// <summary>물고 끌기 종료 시 연속 힘주기 카메라 오프셋을 부드럽게 원래 시점으로 되돌린다.</summary>
        public void ClearMouthDragMotion()
        {
            _dragCamWanted = false;
            _dragCamTargetPos = Vector3.zero;
            _dragCamTargetAngles = Vector3.zero;
            _dragCamTargetFov = 0f;
            _dragCamTension = 0f;
        }

        public override void OnNetworkSpawn()
        {
            bool local = IsOwner;

            // 새 리스너를 켜기 전에 씬의 Overview 리스너부터 꺼서 한 프레임 중복을 막는다.
            if (local)
                PrototypeSceneContext.SetGameplayCameraActive(true);

            if (_playerCamera != null)
                _playerCamera.enabled = local;

            if (_audioListener != null)
                _audioListener.enabled = local;

            if (!local)
            {
                enabled = false;
                return;
            }

            SetCursorLocked(true);
            Services.TryGet(out _userSettings);

            // 관전 시스템(SpectatorController)이 사망 중 이 카메라/리스너를 대신 켜므로,
            // 여기서는 생존 여부에 따라 초기·이후 상태를 맞추기만 한다.
            _sanity = GetComponent<SanityNetworkState>();
            if (_sanity != null)
            {
                _sanity.AliveStateChanged += HandleAliveStateChanged;
                if (!_sanity.HasSanity)
                    HandleAliveStateChanged(false);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (!IsOwner)
                return;

            if (_sanity != null)
                _sanity.AliveStateChanged -= HandleAliveStateChanged;
            _sanity = null;

            // Overview 리스너를 되살리기 전에 플레이어 쪽을 먼저 끈다.
            ResetCameraPunch(restoreTransform: true);
            if (_playerCamera != null)
                _playerCamera.enabled = false;

            if (_audioListener != null)
                _audioListener.enabled = false;

            PrototypeSceneContext.SetGameplayCameraActive(false);
            SetCursorLocked(false);
        }

        private void Update()
        {
            if (_settings == null || _input == null || _cameraPivot == null || LookLocked)
                return;

            // ESC 는 일시정지 메뉴가 가져갔고, 커서 잠금도 그 메뉴가 관리한다
            // → docs/project/pause-menu-system.md §3.5 (PM-3 해소안 A).
            // 여기서는 커서가 풀린 동안 시점이 돌지 않게 막기만 한다.
            if (Cursor.lockState != CursorLockMode.Locked)
                return;

            Vector2 look = _input.Look * (_settings.MouseSensitivity * LookSensitivityScale(_userSettings));
            if (_userSettings != null && _userSettings.InvertMouseY)
                look.y = -look.y;
            transform.Rotate(Vector3.up, look.x, Space.World);

            _pitch = Mathf.Clamp(_pitch - look.y, -_settings.PitchLimit, _settings.PitchLimit);
            _cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            _networkPitch.Value = _pitch;
        }

        private void LateUpdate()
        {
            if ((!_punchActive && !_dragCamActive) || !IsOwner || _playerCamera == null)
                return;

            // 카지노 착석 등 외부 카메라 제어 중에는 포즈를 덮어쓰지 않고 반동만 비운다.
            if (LookLocked)
            {
                ResetCameraPunch(restoreTransform: false);
                return;
            }

            float dt = Time.deltaTime;
            Vector3 totalPos = Vector3.zero;
            Vector3 totalAngles = Vector3.zero;
            float totalFov = 0f;

            if (_punchActive)
            {
                float decay = Mathf.Exp(-13.5f * dt);
                _punchPos *= decay;
                _punchAngles *= decay;
                _punchFov *= Mathf.Exp(-11f * dt);
                _punchTrauma = Mathf.MoveTowards(_punchTrauma, 0f, 2.8f * dt);

                float shake = _punchTrauma * _punchTrauma;
                float t = Time.unscaledTime * 34f + _punchSeed;
                Vector3 jitterAngles = shake > 0.001f
                    ? new Vector3(
                        (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 5.2f * shake,
                        (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 3.6f * shake,
                        (Mathf.PerlinNoise(t * 1.1f, 1.9f) - 0.5f) * 6.4f * shake)
                    : Vector3.zero;

                totalPos += _punchPos;
                totalAngles += _punchAngles + jitterAngles;
                totalFov += _punchFov;

                if (_punchPos.sqrMagnitude < 1e-6f
                    && _punchAngles.sqrMagnitude < 0.0004f
                    && Mathf.Abs(_punchFov) < 0.02f
                    && _punchTrauma <= 0.001f)
                {
                    _punchActive = false;
                    _punchPos = Vector3.zero;
                    _punchAngles = Vector3.zero;
                    _punchFov = 0f;
                    _punchTrauma = 0f;
                }
            }

            if (_dragCamActive)
            {
                float blend = 1f - Mathf.Exp(-11f * dt);
                _dragCamPos = Vector3.Lerp(_dragCamPos, _dragCamTargetPos, blend);
                _dragCamAngles = Vector3.Lerp(_dragCamAngles, _dragCamTargetAngles, blend);
                _dragCamFov = Mathf.Lerp(_dragCamFov, _dragCamTargetFov, blend);

                Vector3 strainJitter = Vector3.zero;
                if (_dragCamWanted && _dragCamTension > 0.18f)
                {
                    float st = Time.unscaledTime * 42f;
                    float amp = (_dragCamTension - 0.18f) * 1.15f;
                    strainJitter = new Vector3(
                        (Mathf.PerlinNoise(st, 1.7f) - 0.5f) * amp,
                        (Mathf.PerlinNoise(2.3f, st) - 0.5f) * amp * 0.7f,
                        (Mathf.PerlinNoise(st * 1.2f, 4.1f) - 0.5f) * amp * 1.3f);
                }

                totalPos += _dragCamPos;
                totalAngles += _dragCamAngles + strainJitter;
                totalFov += _dragCamFov;

                if (!_dragCamWanted
                    && _dragCamPos.sqrMagnitude < 1e-6f
                    && _dragCamAngles.sqrMagnitude < 0.0004f
                    && Mathf.Abs(_dragCamFov) < 0.02f)
                {
                    _dragCamActive = false;
                    _dragCamPos = Vector3.zero;
                    _dragCamAngles = Vector3.zero;
                    _dragCamFov = 0f;
                }
            }

            if (!_punchActive && !_dragCamActive)
            {
                RestoreCameraBase();
                return;
            }

            _playerCamera.transform.localPosition = _baseCameraLocalPos + totalPos;
            _playerCamera.transform.localRotation = _baseCameraLocalRot * Quaternion.Euler(totalAngles);
            _playerCamera.fieldOfView = _baseCameraFov + totalFov;
        }

        private void CaptureCameraBase()
        {
            if (_cameraBaseCaptured || _playerCamera == null)
                return;

            _baseCameraLocalPos = _playerCamera.transform.localPosition;
            _baseCameraLocalRot = _playerCamera.transform.localRotation;
            _baseCameraFov = _playerCamera.fieldOfView;
            _cameraBaseCaptured = true;
        }

        private void ResetCameraPunch(bool restoreTransform)
        {
            _punchActive = false;
            _punchPos = Vector3.zero;
            _punchAngles = Vector3.zero;
            _punchFov = 0f;
            _punchTrauma = 0f;

            _dragCamActive = false;
            _dragCamWanted = false;
            _dragCamPos = Vector3.zero;
            _dragCamAngles = Vector3.zero;
            _dragCamFov = 0f;
            _dragCamTargetPos = Vector3.zero;
            _dragCamTargetAngles = Vector3.zero;
            _dragCamTargetFov = 0f;
            _dragCamTension = 0f;

            if (restoreTransform)
                RestoreCameraBase();
        }

        private void RestoreCameraBase()
        {
            if (_cameraBaseCaptured && _playerCamera != null)
            {
                _playerCamera.transform.localPosition = _baseCameraLocalPos;
                _playerCamera.transform.localRotation = _baseCameraLocalRot;
                _playerCamera.fieldOfView = _baseCameraFov;
            }
        }

        /// <summary>설정 창의 감도 배율. 개인 설정이 없으면(단독 실행·테스트) 1이다.</summary>
        internal static float LookSensitivityScale(IUserSettings userSettings)
            => userSettings != null ? userSettings.MouseSensitivity : 1f;

        /// <summary>
        /// 사망하면 이 카메라/리스너를 끈다 — 관전 카메라(<see cref="SpectatorController"/>)가
        /// 대신 켜진다. 부활하면 되돌린다.
        /// </summary>
        private void HandleAliveStateChanged(bool alive)
        {
            // 사망 순간에는 연출이 끝날 때까지 생존 카메라를 유지한다. 관전 컨트롤러가
            // 카메라를 넘기는 시점에 SetSurvivorCameraActive(false)를 호출한다.
            if (alive)
                SetSurvivorCameraActive(true);
        }

        public void SetSurvivorCameraActive(bool active)
        {
            if (_playerCamera != null)
                _playerCamera.enabled = active;
            if (_audioListener != null)
                _audioListener.enabled = active;
        }

        /// <summary>
        /// 스폰·디스폰 시의 초기 잠금·해제만 여기서 한다. 플레이 중의 커서 전환은
        /// 일시정지 메뉴가 담당한다 → docs/architecture/pause-menu.md §6.1
        /// </summary>
        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
