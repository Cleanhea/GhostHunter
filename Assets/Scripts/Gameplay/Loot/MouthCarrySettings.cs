using GhostHunter.Core.Audio;
using UnityEngine;

namespace GhostHunter.Gameplay.Loot
{
    /// <summary>
    /// 입 운반(물기·뱉기·끌기)과 맨손 밀치기의 튜닝 값 → docs/project/theft-system.md §3·§4.
    /// 기획서 원문에 있는 값(최대 용량 100, 무게 1점당 3%·최대 60%, 볼 단계 30·60·90, 길게 누름 2초)과
    /// 원문에 없어 임시로 둔 값([TEMP])을 함께 담는다. [TEMP] 값은 기획이 정해지면 바꾼다.
    /// 파일·에셋 GUID는 옛 FurnitureThrowSettings 것을 그대로 이어받았다(가구 프리팹·Player 프리팹 참조 유지).
    /// </summary>
    [CreateAssetMenu(
        fileName = "MouthCarrySettings_Default",
        menuName = "GhostHunter/Mouth Carry Settings")]
    public sealed class MouthCarrySettings : ScriptableObject
    {
        [Header("물기 (F)")]
        [Tooltip("[TEMP] 재물을 조준·물 수 있는 최대 거리(m, 눈 → 재물 표면). 옛 가구 잡기 사거리 2m를 이어받았다.")]
        [SerializeField, Min(0.1f)] private float _biteRange = 2f;

        [Tooltip("입 안 최대 용량. 원문 값 100.")]
        [SerializeField, Min(1)] private int _mouthCapacity = 100;

        [Header("재물 크기·무게 자동 계산 [TEMP] — 재물마다 덮어쓸 수 있다")]
        [Tooltip("[TEMP] 재물 경계 상자 부피 1㎥당 점유 용량. 결과가 최대 용량을 넘으면 입 밖에 물고 끈다.")]
        [SerializeField, Min(0f)] private float _capacityPerCubicMeter = 250f;

        [Tooltip("[TEMP] 자동 계산한 점유 용량의 최솟값.")]
        [SerializeField, Min(1)] private int _minimumCapacity = 1;

        [Tooltip("[TEMP] 가구 질량 1kg당 무게 점수. 귀중품은 0점.")]
        [SerializeField, Min(0f)] private float _weightPerKilogram = 0.25f;

        [Header("이동 속도")]
        [Tooltip("총 무게 1점당 기본 이동 속도 감소율. 원문 값 3%.")]
        [SerializeField, Range(0f, 1f)] private float _speedPenaltyPerWeight = 0.03f;

        [Tooltip("이동 속도 감소율 상한. 원문 값 60%.")]
        [SerializeField, Range(0f, 1f)] private float _maxSpeedPenalty = 0.6f;

        [Header("볼 부풂 단계 (입 안 용량 합계 기준, 원문 값)")]
        [SerializeField, Min(0)] private int _cheekStage1 = 30;
        [SerializeField, Min(0)] private int _cheekStage2 = 60;
        [SerializeField, Min(0)] private int _cheekStage3 = 90;

        [Header("뱉기 (R)")]
        [Tooltip("R을 누르고 있는 동안 다음 재물을 뱉는 간격(초). 원문 값 2초.")]
        [SerializeField, Min(0.1f)] private float _spitRepeatInterval = 2f;

        [Tooltip("[TEMP] 뱉은 재물이 눈앞에서 나오는 거리(m, 재물 반지름에 더한다).")]
        [SerializeField, Min(0f)] private float _spitDistance = 0.5f;

        [Tooltip("[TEMP] 뱉은 가구가 앞으로 받는 속도(m/s).")]
        [SerializeField, Min(0f)] private float _spitForwardSpeed = 3f;

        [Tooltip("[TEMP] 뱉은 가구가 위로 받는 속도(m/s).")]
        [SerializeField, Min(0f)] private float _spitUpwardSpeed = 1.5f;

        [Tooltip("[TEMP] 뱉은 귀중품이 떨어지는 수평 거리(m).")]
        [SerializeField, Min(0f)] private float _valuableSpitDistance = 1f;

        [Tooltip("서버가 받아들이는 뱉기 요청 최소 간격(초). 연타는 허용하되 한 프레임 중복을 막는다.")]
        [SerializeField, Min(0f)] private float _spitServerMinInterval = 0.1f;

        [Header("끌기 — 시야 살짝 아래에 문 점이 붙고 가구 물리가 플레이어에 반영된다 [TEMP]")]
        [Tooltip("[TEMP] 입 위치 — 눈(시야)에서 아래로(m). 시야 살짝 아래 두더지 앞니 바로 앞에 문 점이 걸린다.")]
        [SerializeField, Min(0f)] private float _mouthBelowEyes = 0.22f;

        [Tooltip("[TEMP] 입 높이 최솟값(m, 발 기준). 엎드려도 바닥 아래로 내려가지 않는다.")]
        [SerializeField, Min(0f)] private float _mouthMinHeight = 0.15f;

        [Tooltip("[TEMP] 입 위치 — 몸 중심에서 앞으로(m).")]
        [SerializeField, Min(0f)] private float _mouthForward = 0.34f;

        [Tooltip("[TEMP] 물었을 때 문 점과 입이 서로 맞물리는 시간(초). 이후로는 입에 붙어 있다.")]
        [SerializeField, Min(0f)] private float _dragSnapSeconds = 0.2f;

        [Tooltip("[TEMP] 문 점을 입에 붙여 두는 관절의 단단함(1/s², 질량에 곱한다). 클수록 입에서 덜 늘어진다.")]
        [SerializeField, Min(1f)] private float _dragStiffness = 300f;

        [Tooltip("[TEMP] 관절 감쇠비. 1이면 출렁임 없이 붙는다.")]
        [SerializeField, Range(0f, 2f)] private float _dragDampingRatio = 0.9f;

        [Tooltip("[TEMP] 관절이 수평으로 낼 수 있는 최대 가속도(m/s², 질량에 곱한다).")]
        [SerializeField, Min(1f)] private float _dragMaxAcceleration = 25f;

        [Tooltip("[TEMP] 관절이 수직으로 낼 수 있는 최대 가속도(m/s², 질량에 곱한다). 중력(9.81)보다 작아 한쪽 끝만 들려 바닥에 질질 끌리고, 난간 밖으로 빠지면 아래로 떨어지며 플레이어를 당긴다.")]
        [SerializeField, Min(0f)] private float _dragVerticalMaxAcceleration = 6f;

        [Tooltip("[TEMP] 끄는 동안 가구 회전 감쇠. 매달린 가구가 팽이처럼 돌지 않게 한다.")]
        [SerializeField, Min(0f)] private float _dragAngularDamping = 1.5f;

        [Tooltip("[TEMP] 끌기 반작용 계산에 쓰는 플레이어 유효 질량(kg). 가구가 무거울수록 플레이어가 가구에 더 강하게 끌려간다.")]
        [SerializeField, Min(1f)] private float _dragPlayerMass = 20f;

        [Tooltip("[TEMP] 입과 문 점 사이의 수평 여유(m). 이 안에서는 일반 이동을 방해하지 않는다.")]
        [SerializeField, Min(0f)] private float _dragTetherSlack = 0.08f;

        [Tooltip("[TEMP] 입과 문 점 사이의 최대 수평 거리(m). 벽에 걸리거나 가구가 밀리면 플레이어가 이 거리 안으로 딸려온다(자동으로 놓치지 않는다).")]
        [SerializeField, Min(0.05f)] private float _dragTetherMaxDistance = 0.25f;

        [Tooltip("[TEMP] 수평 여유를 넘겼을 때 가구 쪽으로 플레이어를 당기는 반응 강도(1/s, 질량비 반영).")]
        [SerializeField, Min(0f)] private float _dragPlayerPullStiffness = 28f;

        [Tooltip("[TEMP] 문 점이 입보다 이 높이(m) 넘게 올라가면(리프트·충격·난간 추락) 플레이어도 위로 매달려 끌려간다.")]
        [SerializeField, Min(0f)] private float _dragVerticalUpSlack = 0.35f;

        [Tooltip("[TEMP] 공중·점프 중 입이 문 점보다 이 높이(m) 넘게 올라가지 못하게 아래로 당긴다.")]
        [SerializeField, Min(0f)] private float _dragVerticalDownSlack = 0.25f;

        [Header("가치 — 가구 자동 가격 [TEMP]")]
        [Tooltip("[TEMP] 가구 점유 용량이 이 값 이하면 $2, 다음 값 이하면 $3, 최대 용량 이하면 $5, 넘으면(끄는 가구) $10.")]
        [SerializeField, Min(1)] private int _priceTwoMaxCapacity = 25;
        [SerializeField, Min(1)] private int _priceThreeMaxCapacity = 50;

        [Header("재물 내구도 [TEMP]")]
        [Tooltip("[TEMP] 밀쳐지거나 귀신에게 맞아 재물을 억지로 뱉었을 때(끌던 재물 포함) 그 재물의 내구도가 깎이는 양(0~100). " +
            "정산 가치 = 원가 × 내구도%(2026-12-11 사용자 확정).")]
        [SerializeField, Range(0, 100)] private int _hitSpitDurabilityLoss = 10;

        [Header("시체 물기 [TEMP] (2026-12-11 — 부활 소환진까지 물고 와서 뱉기)")]
        [Tooltip("[TEMP] 시체가 입 안에서 차지하는 용량. 최대 용량과 같으면 시체를 문 동안 다른 것을 물 수 없다.")]
        [SerializeField, Range(1, 255)] private int _corpseCapacity = 100;

        [Tooltip("[TEMP] 시체 무게 점수(1점당 이동 속도 감소는 위 무게 설정을 따른다).")]
        [SerializeField, Range(0, 255)] private int _corpseWeight = 10;

        [Header("플레이어 밀치기 (맨손, 좌클릭 한 번)")]
        [Tooltip("다른 플레이어를 밀칠 수 있는 최대 거리(m, 눈 → 대상 몸 표면).")]
        [SerializeField, Min(0.1f)] private float _shoveMaxDistance = 2f;

        [Tooltip("밀쳤을 때 대상이 받는 수평 속도(m/s). 감속은 PlayerMoveSettings 의 넉백 감속을 따른다.")]
        [SerializeField, Min(0f)] private float _shoveMaxSpeed = 9f;

        [Tooltip("밀쳤을 때 대상이 위로 받는 속도(m/s). 바닥에서 살짝 뜨게 해 마찰 없이 밀리게 한다.")]
        [SerializeField, Min(0f)] private float _shoveUpwardSpeed = 2f;

        [Tooltip("밀치기 뒤 다시 밀칠 수 있을 때까지의 대기(초). 서버가 검사한다.")]
        [SerializeField, Min(0f)] private float _shoveCooldown = 0.6f;

        [Header("플레이어 밀치기 이펙트 [TEMP]")]
        [Tooltip("[TEMP] 밀치기 3D 충격파·바람줄기·먼지 이펙트 크기 배율.")]
        [SerializeField, Range(0.25f, 2.5f)] private float _shoveEffectScale = 1f;

        [Tooltip("[TEMP] 밀치기 시 미는 사람·밀쳐진 사람의 1인칭 카메라 반동 강도 배율.")]
        [SerializeField, Range(0f, 2f)] private float _shoveCameraPunchScale = 1f;

        [Tooltip("[TEMP] 밀치기 타격·바람 효과음 기본 음량(사용자 SFX 볼륨에 곱해진다).")]
        [SerializeField, Range(0f, 1f)] private float _shoveSfxVolume = 0.85f;

        [Tooltip("선택 배선 — 전용 밀치기 효과음 큐. 비워 두면 런타임 합성 타격·풍압음을 재생한다.")]
        [SerializeField] private SoundCue _shoveImpactCue;

        [Header("야구 배트 밀치기 [TEMP]")]
        [Tooltip("[TEMP] 야구 배트를 들고 밀칠 수 있는 최대 거리(m).")]
        [SerializeField, Min(0.1f)] private float _batShoveMaxDistance = 2.6f;

        [Tooltip("[TEMP] 야구 배트 강타 시 대상이 받는 수평 속도(m/s). 맨손보다 훨씬 멀리 날아간다.")]
        [SerializeField, Min(0f)] private float _batShoveMaxSpeed = 22f;

        [Tooltip("[TEMP] 야구 배트 강타 시 대상이 위로 뜨는 속도(m/s). 포물선을 그리며 날아간다.")]
        [SerializeField, Min(0f)] private float _batShoveUpwardSpeed = 6.5f;

        [Tooltip("[TEMP] 야구 배트 스윙·타격 쿨다운(초).")]
        [SerializeField, Min(0f)] private float _batShoveCooldown = 0.95f;

        [Header("귀신·물건 밀치기 [TEMP] (2026-12-11 사용자 확정: 귀신은 잠깐 기절 + 밀림)")]
        [Tooltip("[TEMP] 맨손으로 귀신을 쳤을 때 귀신이 밀려나는 거리(m). NavMesh 위에서만 밀린다.")]
        [SerializeField, Min(0f)] private float _ghostShoveDistance = 1.5f;

        [Tooltip("[TEMP] 배트로 귀신을 쳤을 때 밀려나는 거리(m).")]
        [SerializeField, Min(0f)] private float _ghostBatShoveDistance = 3f;

        [Tooltip("[TEMP] 맨손으로 친 귀신이 멈춰 있는 시간(초).")]
        [SerializeField, Min(0f)] private float _ghostStunSeconds = 1.5f;

        [Tooltip("[TEMP] 배트로 친 귀신이 멈춰 있는 시간(초).")]
        [SerializeField, Min(0f)] private float _ghostBatStunSeconds = 3f;

        [Tooltip("[TEMP] 같은 귀신이 다시 기절할 수 있을 때까지의 대기(초) — 연타로 묶어 두지 못하게 한다. 대기 중에도 밀리기는 한다.")]
        [SerializeField, Min(0f)] private float _ghostStunCooldown = 5f;

        [Tooltip("[TEMP] 맨손으로 가구(길 막는 물건)를 쳤을 때 가구가 받는 속도 변화(m/s, 질량 무관). 무거운 가구도 조금은 밀린다.")]
        [SerializeField, Min(0f)] private float _furnitureShoveSpeed = 2.5f;

        [Tooltip("[TEMP] 배트로 가구를 쳤을 때 가구가 받는 속도 변화(m/s).")]
        [SerializeField, Min(0f)] private float _furnitureBatShoveSpeed = 5f;

        [Tooltip("클래식 목재 야구 배트 3D 메시(SM_BaseballBat). 비워 두면 런타임 절차 메시로 폴백한다.")]
        [SerializeField] private Mesh _batMesh;

        [Tooltip("배트 서브메시 4종 머티리얼(0=우드, 1=그립, 2=크림슨 띠, 3=골드 링).")]
        [SerializeField] private Material[] _batMaterials;

        [Header("입 운반 연출 (물기·끌기·뱉기) [TEMP]")]
        [Tooltip("[TEMP] 1인칭에서 두더지 주둥이·앞니 3D 뷰모델을 표시해 가구를 실제로 물고 끄는 모습을 보여 준다.")]
        [SerializeField] private bool _biteViewmodelEnabled = true;

        [Tooltip("[TEMP] 물기·뱉기·바닥 끌림 먼지·자동 반출 3D 이펙트 크기 배율.")]
        [SerializeField, Range(0.25f, 2f)] private float _biteEffectScale = 1f;

        [Tooltip("[TEMP] 물기 턱 런지·뱉기 반동·끄는 중 힘주기 카메라 흔들림 강도 배율.")]
        [SerializeField, Range(0f, 2f)] private float _biteCameraEffectScale = 1f;

        [Tooltip("[TEMP] 물기·삼키기·뱉기·자동 반출 효과음 기본 음량(사용자 SFX 볼륨에 곱해진다).")]
        [SerializeField, Range(0f, 1f)] private float _biteSfxVolume = 0.85f;

        [Tooltip("[TEMP] 가구를 바닥에 끌 때 재생되는 마찰음(드르륵) 최대 음량.")]
        [SerializeField, Range(0f, 1f)] private float _dragScrapeVolume = 0.55f;

        [Tooltip("선택 배선 — 큰 가구를 물고 끌기 시작할 때 효과음 큐. 비워 두면 런타임 합성 물기음을 재생한다.")]
        [SerializeField] private SoundCue _biteDragCue;

        [Tooltip("선택 배선 — 작은 재물을 입에 삼킬 때 효과음 큐. 비워 두면 런타임 합성 삼키기음을 재생한다.")]
        [SerializeField] private SoundCue _biteSwallowCue;

        [Tooltip("선택 배선 — 재물을 뱉거나 놓을 때 효과음 큐. 비워 두면 런타임 합성 뱉기음을 재생한다.")]
        [SerializeField] private SoundCue _spitCue;

        public float BiteRange => _biteRange;
        public int MouthCapacity => _mouthCapacity;
        public float CapacityPerCubicMeter => _capacityPerCubicMeter;
        public int MinimumCapacity => _minimumCapacity;
        public float WeightPerKilogram => _weightPerKilogram;
        public float SpeedPenaltyPerWeight => _speedPenaltyPerWeight;
        public float MaxSpeedPenalty => _maxSpeedPenalty;
        public int CheekStage1 => _cheekStage1;
        public int CheekStage2 => _cheekStage2;
        public int CheekStage3 => _cheekStage3;
        public float SpitRepeatInterval => _spitRepeatInterval;
        public float SpitDistance => _spitDistance;
        public float SpitForwardSpeed => _spitForwardSpeed;
        public float SpitUpwardSpeed => _spitUpwardSpeed;
        public float ValuableSpitDistance => _valuableSpitDistance;
        public float SpitServerMinInterval => _spitServerMinInterval;
        public float MouthBelowEyes => _mouthBelowEyes;
        public float MouthMinHeight => _mouthMinHeight;
        public float MouthForward => _mouthForward;
        public float DragSnapSeconds => _dragSnapSeconds;
        public float DragStiffness => _dragStiffness;
        public float DragDampingRatio => _dragDampingRatio;
        public float DragMaxAcceleration => _dragMaxAcceleration;
        public float DragVerticalMaxAcceleration => _dragVerticalMaxAcceleration;
        public float DragAngularDamping => _dragAngularDamping;
        public float DragPlayerMass => _dragPlayerMass;
        public float DragTetherSlack => _dragTetherSlack;
        public float DragTetherMaxDistance => Mathf.Max(_dragTetherSlack, _dragTetherMaxDistance);
        public float DragPlayerPullStiffness => _dragPlayerPullStiffness;
        public float DragVerticalUpSlack => _dragVerticalUpSlack;
        public float DragVerticalDownSlack => _dragVerticalDownSlack;
        public int PriceTwoMaxCapacity => _priceTwoMaxCapacity;
        public int PriceThreeMaxCapacity => Mathf.Max(_priceTwoMaxCapacity, _priceThreeMaxCapacity);
        public float ShoveMaxDistance => _shoveMaxDistance;
        public float ShoveMaxSpeed => _shoveMaxSpeed;
        public float ShoveUpwardSpeed => _shoveUpwardSpeed;
        public float ShoveCooldown => _shoveCooldown;
        public float ShoveEffectScale => _shoveEffectScale;
        public float ShoveCameraPunchScale => _shoveCameraPunchScale;
        public float ShoveSfxVolume => _shoveSfxVolume;
        public SoundCue ShoveImpactCue => _shoveImpactCue;
        public float BatShoveMaxDistance => _batShoveMaxDistance;
        public float BatShoveMaxSpeed => _batShoveMaxSpeed;
        public float BatShoveUpwardSpeed => _batShoveUpwardSpeed;
        public float BatShoveCooldown => _batShoveCooldown;
        public int HitSpitDurabilityLoss => _hitSpitDurabilityLoss;
        public int CorpseCapacity => _corpseCapacity;
        public int CorpseWeight => _corpseWeight;
        public float GhostShoveDistance => _ghostShoveDistance;
        public float GhostBatShoveDistance => _ghostBatShoveDistance;
        public float GhostStunSeconds => _ghostStunSeconds;
        public float GhostBatStunSeconds => _ghostBatStunSeconds;
        public float GhostStunCooldown => _ghostStunCooldown;
        public float FurnitureShoveSpeed => _furnitureShoveSpeed;
        public float FurnitureBatShoveSpeed => _furnitureBatShoveSpeed;
        public Mesh BatMesh => _batMesh;
        public Material[] BatMaterials => _batMaterials;
        public bool BiteViewmodelEnabled => _biteViewmodelEnabled;
        public float BiteEffectScale => _biteEffectScale;
        public float BiteCameraEffectScale => _biteCameraEffectScale;
        public float BiteSfxVolume => _biteSfxVolume;
        public float DragScrapeVolume => _dragScrapeVolume;
        public SoundCue BiteDragCue => _biteDragCue;
        public SoundCue BiteSwallowCue => _biteSwallowCue;
        public SoundCue SpitCue => _spitCue;
    }
}
