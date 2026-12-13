using System.Collections.Generic;
using GhostHunter.Core;
using GhostHunter.Core.Steam;
using GhostHunter.Gameplay.Ghost;
using GhostHunter.Gameplay.Interaction;
using GhostHunter.Gameplay.Player;
using UnityEngine;

namespace GhostHunter.Gameplay.Map
{
    /// <summary>
    /// 드릴카 선반(2026-11-09 사용자 확정). 상점에서 산 팀 공동 아이템(<see cref="IStageShopService.Shelf"/>)을 선반 면에
    /// 품목별로 차곡차곡 쌓아 보여 주고, 각 상자(<see cref="DrillCarShelfItem"/>)에서 E 를 누르면 그 사람이 하나를 꺼내 갖는다
    /// (서버 판정은 <c>PlayerInteractor</c>). 재고가 바뀔 때마다 모든 피어가 같은 배치로 다시 쌓는다 — 복제할 상태가 없다.
    ///
    /// <para><b>보이기(2026-12-13 사용자 요청 "아이템이 잘 안 보인다").</b> 상자마다 반전 껍데기 외곽선(호박색, 숨쉬듯 오르내림)과
    /// 앞면 아이콘 라벨(unlit — 어두운 칸에서도 보임)을 붙이고, 로컬 플레이어가 조준한 품목은 흰 굵은 외곽선으로 강조한다.
    /// 설정은 <see cref="DrillCarShelfSettings"/>(드릴카 프리팹의 <c>DrillCarSafeZone</c>).</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DrillCarItemShelf : MonoBehaviour
    {
        /// <summary>
        /// 한 줄에 위로 쌓는 상자 수. 넘치면 옆 줄로 간다. 2026-12-13 상자를 키우며 4 → 3 — 가장 높은 상자(0.115m)
        /// 세 단이 0.35m 라 칸 간격(0.5m)의 윗판에 닿지 않는다.
        /// </summary>
        private const int StackHeight = 3;
        /// <summary>
        /// 품목마다 그리는 최대 줄 수 — 선반을 넘치지 않게 한다(품목당 최대 8개 표시, 꺼내기는 재고 전부). 2026-12-13 선반을
        /// 플레이어 크기(길이 2.4m)로 줄이며 3 → 2. 네 품목이 모두 가득해도 약 2.1m 다.
        /// </summary>
        private const int MaxColumnsPerItem = 2;
        /// <summary>라벨이 상자 앞면에서 떨어진 거리(m) — 면과 겹쳐 깜빡이지 않게.</summary>
        private const float LabelOffset = 0.0025f;
        private const float ColumnGap = 0.02f;
        private const float SectionGap = 0.06f;

        // 선반 면 재기 — 앵커 아래로 같은 선반 충돌체의 칸 윗면을 차례로 찾아 높이로 가운데 칸을 고르고, 그 칸과 같은 높이
        // (±ProbeTolerance)로 이어지는 구간의 가운데에 쌓는다. 2026-12-13 부터 선반은 플레이어 크기 3단(`DrillCar_ItemShelf`,
        // 실내 바닥에서 0.30·0.80·1.30m, 길이 2.4m)이라 가운데 칸 0.80m — 눈높이(1.2m) 아래에서 내려다보인다.
        // 예전 모델 선반(5단, 높이 약 3.4m)은 드릴카 프리팹에서 꺼 두었다.
        private const int MaxTiers = 10;
        private const float TierSearchDepth = 3f;
        /// <summary>찾은 윗면 바로 아래(판 안)에서 다음 레이를 쏜다 — 판 아랫면은 뒷면이라 맞지 않고 다음 칸 윗면이 맞는다.</summary>
        private const float TierSkip = 0.005f;
        private const float ProbeStep = 0.02f;
        private const float ProbeRangeX = 7f;
        private const float ProbeRangeZ = 1f;
        private const float ProbeAbove = 0.05f;
        private const float ProbeDepth = 0.4f;
        private const float ProbeTolerance = 0.02f;

        /// <summary>서버가 꺼내기를 받아 주는 선반(앵커)과 플레이어 사이 최대 거리(m).</summary>
        public const float InteractDistance = 3f;

        private readonly List<GameObject> _views = new();
        private readonly List<float> _tiers = new();
        private readonly Dictionary<ShopItem, Mesh> _meshes = new();
        private readonly Dictionary<ShopItem, Material> _materials = new();
        private Material[] _batMaterials;
        private Texture2D _batWoodTexture;
        private readonly Dictionary<ShopItem, Material> _outlineMaterials = new();
        private readonly Dictionary<ShopItem, Mesh> _outlineMeshes = new();
        private DrillCarShelfSettings _settings;
        private ILocalPlayerContext _localPlayer;
        private Texture2D _plateTexture;
        private Sprite _plateSprite;
        private Texture2D _borderTexture;
        private Sprite _borderSprite;
        private IStageShopService _shop;
        private Transform _root;
        private ShelfStock _shown;
        private bool _built;
        // 상자 묶음의 바닥 가운데(앵커 로컬) — 선반 면 높이, 길이·깊이 방향 가운데.
        private Vector3 _stackBase;

        /// <summary>상자 묶음의 바닥 가운데(월드). 서버 거리 판정에 쓴다.</summary>
        public Vector3 Anchor => _root != null ? _root.TransformPoint(_stackBase) : transform.position;

        /// <summary>앵커 아래에서 선반 면을 찾아 그 위 가운데에 쌓는가. 못 찾았으면 앵커 자리에 쌓는다.</summary>
        public bool FoundShelfSurface { get; private set; }

        /// <summary>상자 묶음의 가운데(앵커 로컬 X).</summary>
        public float StackCenterX => _stackBase.x;

        /// <summary>상자를 올린 칸 윗면 높이(앵커 로컬 Y).</summary>
        public float StackBaseHeight => _stackBase.y;

        /// <summary>찾은 선반 칸 윗면 높이들(앵커 로컬 Y, 위에서 아래 순).</summary>
        public IReadOnlyList<float> TierHeights => _tiers;

        /// <summary>쌓는 기준 면(앵커). 테스트가 상자 위치를 이 좌표계로 잰다.</summary>
        public Transform StackRoot => _root;

        public int CountOf(ShopItem item) => _shop != null && _shop.IsAvailable ? _shop.Shelf.CountOf(item) : 0;

        private void Start()
        {
            if (!Services.TryGet(out _shop))
                return;

            DrillCarSafeZone zone = FindFirstObjectByType<DrillCarSafeZone>();
            if (zone == null)
                return;

            _settings = zone.ItemShelfSettings;
            _root = zone.ItemShelfAnchor;
            if (_root == null)
                _root = BuildTemporaryShelf(zone);
            // 상자를 만들기 전에 잰다 — 상자 충돌체가 선반 면으로 잡히지 않게.
            _stackBase = MeasureShelf();

            _shop.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (_shop != null)
                _shop.Changed -= Refresh;
            foreach (Mesh mesh in _meshes.Values)
                Destroy(mesh);
            _meshes.Clear();
            foreach (Material material in _materials.Values)
                Destroy(material);
            _materials.Clear();
            foreach (Material material in _outlineMaterials.Values)
                Destroy(material);
            _outlineMaterials.Clear();
            foreach (Mesh mesh in _outlineMeshes.Values)
                Destroy(mesh);
            _outlineMeshes.Clear();
            if (_plateSprite != null)
                Destroy(_plateSprite);
            if (_plateTexture != null)
                Destroy(_plateTexture);
            if (_borderSprite != null)
                Destroy(_borderSprite);
            if (_borderTexture != null)
                Destroy(_borderTexture);
            if (_batMaterials != null)
            {
                for (int i = 0; i < _batMaterials.Length; i++)
                {
                    if (_batMaterials[i] != null)
                        Destroy(_batMaterials[i]);
                }
                _batMaterials = null;
            }
            if (_batWoodTexture != null)
            {
                Destroy(_batWoodTexture);
                _batWoodTexture = null;
            }
        }

        /// <summary>재고가 달라졌을 때만 다시 쌓는다(Steam 로비 갱신·로컬 상태 재전송은 같은 값으로도 자주 온다).</summary>
        private void Refresh()
        {
            if (_root == null)
                return;
            ShelfStock stock = _shop != null && _shop.IsAvailable ? _shop.Shelf : default;
            if (_built && stock.Equals(_shown))
                return;
            _built = true;
            _shown = stock;
            Rebuild(stock);
        }

        /// <summary>
        /// 앵커 로컬 X(선반 길이 방향)로 품목 구역을 차례로 놓고, 구역 안에서는 상자를 아래부터 <see cref="StackHeight"/>개씩 쌓은 뒤
        /// 옆 줄로 간다. 전체 묶음이 선반 면 위 가운데(<see cref="MeasureShelf"/>)에 오도록 한다(2026-11-09 사용자 요청).
        /// 재고가 0 인 품목은 자리를 차지하지 않는다.
        /// </summary>
        private void Rebuild(ShelfStock stock)
        {
            foreach (GameObject view in _views)
                Destroy(view);
            _views.Clear();

            float x = _stackBase.x - LayoutWidth(stock) * 0.5f;
            foreach (ShopItem item in StageShopRules.Items)
            {
                int shown = Mathf.Min(stock.CountOf(item), StackHeight * MaxColumnsPerItem);
                if (shown <= 0)
                    continue;

                Vector3 size = SizeOf(item);
                for (int index = 0; index < shown; index++)
                {
                    int column = index / StackHeight;
                    int level = index % StackHeight;
                    var position = new Vector3(
                        x + column * (size.x + ColumnGap) + size.x * 0.5f,
                        _stackBase.y + level * size.y + size.y * 0.5f,
                        _stackBase.z);
                    _views.Add(CreateView(item, size, position, index));
                }

                int columns = (shown + StackHeight - 1) / StackHeight;
                x += columns * (size.x + ColumnGap) + SectionGap;
            }
        }

        /// <summary>
        /// 상자 묶음의 바닥 가운데(앵커 로컬). 앵커는 선반 근처 한 점일 뿐 칸 위·가운데라는 보장이 없어서(모델 임포트 콜라이더),
        /// 앵커 아래로 같은 선반 충돌체의 칸 윗면을 모두 찾아 <b>높이로 가운데 칸</b>을 고르고(2026-11-09 사용자 요청 "높이에서 중앙"),
        /// 그 높이로 이어지는 구간을 앵커 X(길이)·Z(깊이) 축으로 훑어 가운데를 쓴다.
        /// 앵커 아래에 면이 없으면(콜라이더가 없는 임시 선반 등) 앵커 자리에 쌓는다.
        /// </summary>
        private Vector3 MeasureShelf()
        {
            CollectTiers();
            FoundShelfSurface = _tiers.Count > 0;
            if (!FoundShelfSurface)
                return Vector3.zero;
            float surface = _tiers[(_tiers.Count - 1) / 2];

            float minX = 0f, maxX = 0f;
            while (minX - ProbeStep >= -ProbeRangeX && IsSurface(minX - ProbeStep, 0f, surface))
                minX -= ProbeStep;
            while (maxX + ProbeStep <= ProbeRangeX && IsSurface(maxX + ProbeStep, 0f, surface))
                maxX += ProbeStep;
            float centerX = (minX + maxX) * 0.5f;

            float minZ = 0f, maxZ = 0f;
            while (minZ - ProbeStep >= -ProbeRangeZ && IsSurface(centerX, minZ - ProbeStep, surface))
                minZ -= ProbeStep;
            while (maxZ + ProbeStep <= ProbeRangeZ && IsSurface(centerX, maxZ + ProbeStep, surface))
                maxZ += ProbeStep;
            return new Vector3(centerX, surface, (minZ + maxZ) * 0.5f);
        }

        /// <summary>앵커 바로 아래로 내려가며 첫 충돌체(선반)의 칸 윗면 높이를 위에서부터 모은다. 다른 충돌체(바닥)가 나오면 멈춘다.</summary>
        private void CollectTiers()
        {
            _tiers.Clear();
            Collider shelf = null;
            float from = ProbeAbove;
            for (int i = 0; i < MaxTiers; i++)
            {
                if (!TryHitBelow(0f, 0f, from, TierSearchDepth, out RaycastHit hit)
                    || (shelf != null && hit.collider != shelf))
                    break;
                shelf = hit.collider;
                float height = _root.InverseTransformPoint(hit.point).y;
                _tiers.Add(height);
                from = height - TierSkip;
            }
        }

        /// <summary>그 칸 높이 바로 위에서 쏜 레이가 같은 높이 면에 맞는가 — 칸 밖이면 아래 칸·바닥에 맞거나 아무것도 없다.</summary>
        private bool IsSurface(float localX, float localZ, float surface) =>
            TryHitBelow(localX, localZ, surface + ProbeAbove, ProbeAbove + ProbeDepth, out RaycastHit hit)
            && Mathf.Abs(_root.InverseTransformPoint(hit.point).y - surface) <= ProbeTolerance;

        /// <summary>앵커 로컬 (x, fromY, z) 에서 앵커 아래 방향으로 레이를 쏜다. 플레이어는 맞히지 않는다.</summary>
        private bool TryHitBelow(float localX, float localZ, float fromY, float distance, out RaycastHit hit)
        {
            int mask = GameLayers.Player >= 0 ? ~(1 << GameLayers.Player) : ~0;
            Vector3 origin = _root.TransformPoint(new Vector3(localX, fromY, localZ));
            return Physics.Raycast(origin, -_root.up, out hit, distance, mask, QueryTriggerInteraction.Ignore);
        }

        /// <summary><see cref="Rebuild"/> 이 쌓는 상자 묶음의 선반 방향 폭(m). 마지막 줄 뒤의 간격은 빼고 잰다.</summary>
        private static float LayoutWidth(ShelfStock stock)
        {
            float width = 0f;
            bool any = false;
            foreach (ShopItem item in StageShopRules.Items)
            {
                int shown = Mathf.Min(stock.CountOf(item), StackHeight * MaxColumnsPerItem);
                if (shown <= 0)
                    continue;
                int columns = (shown + StackHeight - 1) / StackHeight;
                width += columns * (SizeOf(item).x + ColumnGap) + SectionGap;
                any = true;
            }
            return any ? width - ColumnGap - SectionGap : 0f;
        }

        private GameObject CreateView(ShopItem item, Vector3 size, Vector3 localPosition, int index)
        {
            // 기본 상자의 머티리얼·충돌체를 쓰되, 스케일 대신 크기에 맞춘 메시를 넣는다(스케일 1 규칙).
            GameObject view = GameObject.CreatePrimitive(PrimitiveType.Cube);
            view.name = $"ShelfItem_{item}_{index}";
            view.transform.SetParent(_root, false);
            view.transform.SetLocalPositionAndRotation(localPosition, Quaternion.identity);
            view.GetComponent<MeshFilter>().sharedMesh = MeshOf(item, size);
            view.GetComponent<BoxCollider>().size = size;
            Renderer renderer = view.GetComponent<Renderer>();
            if (item == ShopItem.BaseballBat)
                renderer.sharedMaterials = EnsureBatMaterials();
            else
                renderer.sharedMaterial = MaterialOf(item, renderer.sharedMaterial);
            AddOutline(view.transform, item, size, renderer.sharedMaterials.Length);
            AddLabel(view.transform, item, size);
            view.AddComponent<DrillCarShelfItem>().Initialize(this, item);
            return view;
        }

        /// <summary>
        /// 반전 껍데기 외곽선 — 같은 자리에 살짝 큰 껍데기를 앞면을 버리고(Cull Front) 그린다. 상자는 꼭짓점 8개짜리 껍데기
        /// (모서리 법선이 대각선)라 셰이더가 법선 방향으로 밀어도 틈 없이 고르게 두꺼워진다. 충돌체는 없다.
        /// </summary>
        private void AddOutline(Transform parent, ShopItem item, Vector3 size, int submeshCount)
        {
            Material material = OutlineMaterialOf(item);
            if (material == null)
                return;

            var outline = new GameObject("Outline");
            outline.transform.SetParent(parent, false);
            Mesh mesh = item == ShopItem.BaseballBat ? MeshOf(item, size) : OutlineMeshOf(item, size);
            outline.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = outline.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = material;
            renderer.sharedMaterials = materials;
        }

        /// <summary>상자 앞면(방 쪽, 앵커 로컬 -Z) 아이콘 라벨 — 어두운 바탕·호박색 테두리·흰 아이콘. 빛을 받지 않는다.</summary>
        private void AddLabel(Transform parent, ShopItem item, Vector3 size)
        {
            Sprite icon = _settings != null ? _settings.IconOf(item) : null;
            if (icon == null)
                return;

            var label = new GameObject("Label");
            label.transform.SetParent(parent, false);
            label.transform.localPosition = new Vector3(0f, 0f, -size.z * 0.5f - LabelOffset);

            var plateSize = new Vector2(size.x * 0.88f, size.y * 0.84f);
            SpriteRenderer plate = label.AddComponent<SpriteRenderer>();
            plate.sprite = EnsurePlateSprite();
            plate.drawMode = SpriteDrawMode.Sliced;
            plate.size = plateSize;
            plate.color = _settings.LabelPlateColor;
            plate.sortingOrder = 0;
            plate.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var border = new GameObject("Border");
            border.transform.SetParent(label.transform, false);
            border.transform.localPosition = new Vector3(0f, 0f, -0.0004f);
            SpriteRenderer rim = border.AddComponent<SpriteRenderer>();
            rim.sprite = EnsurePlateSprite(border: true);
            rim.drawMode = SpriteDrawMode.Sliced;
            rim.size = plateSize;
            rim.color = _settings.LabelBorderColor;
            rim.sortingOrder = 1;

            var iconObject = new GameObject("Icon");
            iconObject.transform.SetParent(label.transform, false);
            iconObject.transform.localPosition = new Vector3(0f, 0f, -0.0008f);
            SpriteRenderer iconRenderer = iconObject.AddComponent<SpriteRenderer>();
            iconRenderer.sprite = icon;
            iconRenderer.drawMode = SpriteDrawMode.Sliced;
            float side = Mathf.Min(plateSize.x, plateSize.y) * 0.86f;
            iconRenderer.size = new Vector2(side, side);
            iconRenderer.color = _settings.LabelIconColor;
            iconRenderer.sortingOrder = 2;
        }

        private Material OutlineMaterialOf(ShopItem item)
        {
            if (_outlineMaterials.TryGetValue(item, out Material material))
                return material;

            Material source = _settings != null ? _settings.OutlineMaterial : null;
            if (source == null)
            {
                Shader shader = Shader.Find("GhostHunter/FurnitureOutline");
                if (shader == null)
                    return null;
                source = new Material(shader);
                material = source;
            }
            else
            {
                material = new Material(source);
            }
            material.name = $"ShelfOutline_{item}";
            _outlineMaterials[item] = material;
            return material;
        }

        private Mesh OutlineMeshOf(ShopItem item, Vector3 size)
        {
            if (!_outlineMeshes.TryGetValue(item, out Mesh mesh))
            {
                mesh = BuildHullMesh(size);
                mesh.name = $"ShelfOutline_{item}";
                _outlineMeshes[item] = mesh;
            }
            return mesh;
        }

        /// <summary>
        /// 외곽선 색·두께를 매 프레임 맞춘다 — 평소엔 호박색이 숨쉬듯 오르내리고, 로컬 플레이어가 조준한 품목(같은 품목 전부)은
        /// 흰 굵은 외곽선. 상자 껍데기는 모서리 법선이라 면에서 두께가 1/√3 이 되므로 √3 배로 민다.
        /// </summary>
        private void Update()
        {
            if (_outlineMaterials.Count == 0)
                return;

            if (_localPlayer == null)
                Services.TryGet(out _localPlayer);
            DrillCarShelfItem aimed = _localPlayer != null && _localPlayer.Interactor != null
                ? _localPlayer.Interactor.CurrentShelfItem
                : null;
            ShopItem aimedItem = aimed != null && aimed.Shelf == this ? aimed.Item : ShopItem.None;

            Color idle = _settings != null ? _settings.OutlineColor : new Color(1f, 0.78f, 0.36f, 0.95f);
            Color hot = _settings != null ? _settings.AimedOutlineColor : Color.white;
            float idleWidth = _settings != null ? _settings.OutlineWidth : 0.006f;
            float hotWidth = _settings != null ? _settings.AimedOutlineWidth : 0.014f;
            float depth = _settings != null ? _settings.PulseDepth : 0.45f;
            float period = _settings != null ? _settings.PulseSeconds : 2.4f;
            float breath = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f / Mathf.Max(0.1f, period));

            foreach (KeyValuePair<ShopItem, Material> pair in _outlineMaterials)
            {
                bool isAimed = pair.Key == aimedItem;
                Color color = isAimed ? hot : idle;
                if (!isAimed)
                    color.a *= 1f - depth * breath;
                float width = isAimed ? hotWidth : idleWidth;
                if (pair.Key != ShopItem.BaseballBat)
                    width *= 1.7320508f;
                pair.Value.SetColor(OutlineColorId, color);
                pair.Value.SetFloat(OutlineWidthId, width);
            }
        }

        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        /// <summary>라벨 바탕(채움) 또는 테두리 9-슬라이스 스프라이트 — 둥근 사각형, 런타임 생성.</summary>
        private Sprite EnsurePlateSprite(bool border = false)
        {
            if (!border && _plateSprite != null)
                return _plateSprite;
            if (border && _borderSprite != null)
                return _borderSprite;

            const int size = 48;
            const float radius = 9f;
            const float rim = 2.2f;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x - half) - (half - 1f) + radius;
                    float qy = Mathf.Abs(y - half) - (half - 1f) + radius;
                    float sd = Mathf.Min(Mathf.Max(qx, qy), 0f)
                        + new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude - radius;
                    float outer = Mathf.Clamp01(0.5f - sd);
                    float alpha = border ? Mathf.Min(outer, Mathf.Clamp01(sd + rim + 0.5f)) : outer;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = border ? "ShelfLabelBorder" : "ShelfLabelPlate",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            // 100 px = 1 m 로 두고 9-슬라이스 테두리를 모서리 둥글기만큼 남긴다(라벨 크기는 SpriteRenderer.size 로 정한다).
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 1000f, 0,
                SpriteMeshType.FullRect, new Vector4(radius + 2f, radius + 2f, radius + 2f, radius + 2f));
            sprite.name = texture.name;
            if (border)
            {
                _borderTexture = texture;
                _borderSprite = sprite;
            }
            else
            {
                _plateTexture = texture;
                _plateSprite = sprite;
            }
            return sprite;
        }

        private Mesh MeshOf(ShopItem item, Vector3 size)
        {
            if (!_meshes.TryGetValue(item, out Mesh mesh))
            {
                mesh = item == ShopItem.BaseballBat
                    ? BaseballBatMeshBuilder.BuildShelfMesh(size.x, $"ShelfItem_{item}")
                    : BuildBoxMesh(size);
                mesh.name = $"ShelfItem_{item}";
                _meshes[item] = mesh;
            }
            return mesh;
        }

        private Material[] EnsureBatMaterials()
        {
            if (_batMaterials == null)
                _batMaterials = BaseballBatMeshBuilder.CreateRuntimeMaterials(out _batWoodTexture);
            return _batMaterials;
        }

        private Material MaterialOf(ShopItem item, Material source)
        {
            if (!_materials.TryGetValue(item, out Material material))
            {
                material = new Material(source) { name = $"ShelfItem_{item}", color = ColorOf(item) };
                // 어두운 칸에서도 색이 죽지 않게 상자 색을 조금 스스로 빛나게 한다.
                float emission = _settings != null ? _settings.BoxEmission : 0.22f;
                if (emission > 0f)
                {
                    material.EnableKeyword("_EMISSION");
                    material.SetColor(EmissionColorId, ColorOf(item) * emission);
                    material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                _materials[item] = material;
            }
            return material;
        }

        /// <summary>
        /// 상자 크기(앵커 로컬 X = 선반 길이, Y = 높이, Z = 깊이). 2026-11-09 사용자 요청("선반 아이템이 너무 작다")으로 키웠고,
        /// 2026-12-13 플레이어 크기 선반(칸 간격 0.5m, 판 길이 2.38m)에 맞춰 약 1.2배 더 키웠다. 네 품목이 두 줄씩 가득해도
        /// 약 2.36m 라 판 안에 든다. 앞면 라벨이 아이콘을 담을 만큼 앞면 높이를 0.095m 이상으로 둔다.
        /// </summary>
        private static Vector3 SizeOf(ShopItem item) => item switch
        {
            ShopItem.IronDriver => new Vector3(0.15f, 0.095f, 0.34f),
            ShopItem.IronLighter => new Vector3(0.14f, 0.095f, 0.19f),
            ShopItem.CandleSet => new Vector3(0.20f, 0.115f, 0.28f),
            ShopItem.BaseballBat => new Vector3(0.52f, 0.095f, 0.12f),
            _ => new Vector3(0.16f, 0.10f, 0.16f),
        };

        private static Color ColorOf(ShopItem item) => item switch
        {
            ShopItem.IronDriver => new Color(0.55f, 0.58f, 0.62f),
            ShopItem.IronLighter => new Color(0.75f, 0.2f, 0.15f),
            ShopItem.CandleSet => new Color(1f, 0.85f, 0.4f),
            ShopItem.BaseballBat => new Color(0.76f, 0.48f, 0.22f),
            _ => Color.white,
        };

        /// <summary>
        /// 외곽선 껍데기 — 꼭짓점 8개를 면끼리 나눠 쓰고 법선을 모서리 대각선으로 둔 상자. 법선 방향으로 밀어도 모서리가 벌어지지 않는다.
        /// 원점이 상자 가운데다.
        /// </summary>
        private static Mesh BuildHullMesh(Vector3 size)
        {
            Vector3 h = size * 0.5f;
            var vertices = new Vector3[8];
            var normals = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                var sign = new Vector3((i & 1) != 0 ? 1f : -1f, (i & 2) != 0 ? 1f : -1f, (i & 4) != 0 ? 1f : -1f);
                vertices[i] = Vector3.Scale(sign, h);
                normals[i] = sign.normalized;
            }

            int[][] faces =
            {
                new[] { 1, 3, 7, 5 }, new[] { 0, 4, 6, 2 }, new[] { 2, 6, 7, 3 },
                new[] { 0, 1, 5, 4 }, new[] { 4, 5, 7, 6 }, new[] { 0, 2, 3, 1 },
            };
            var triangles = new List<int>(36);
            foreach (int[] f in faces)
            {
                Vector3 center = (vertices[f[0]] + vertices[f[1]] + vertices[f[2]] + vertices[f[3]]) * 0.25f;
                AddOutward(triangles, vertices, center, f[0], f[1], f[2]);
                AddOutward(triangles, vertices, center, f[0], f[2], f[3]);
            }

            var mesh = new Mesh { vertices = vertices, normals = normals };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>유니티 앞면(바깥에서 시계 방향)이 되도록 감는다 — (b−a)×(c−a) 가 바깥(면 가운데 방향)을 향해야 한다.</summary>
        private static void AddOutward(List<int> triangles, Vector3[] v, Vector3 faceCenter, int a, int b, int c)
        {
            Vector3 cross = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(cross, faceCenter) < 0f)
                (b, c) = (c, b);
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        /// <summary>면마다 정점을 따로 둔 상자(법선이 면에 수직). 원점이 상자 가운데다.</summary>
        private static Mesh BuildBoxMesh(Vector3 size)
        {
            Vector3 h = size * 0.5f;
            Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            var vertices = new Vector3[24];
            var meshNormals = new Vector3[24];
            var triangles = new int[36];
            for (int face = 0; face < 6; face++)
            {
                Vector3 n = normals[face];
                Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 v = Vector3.Cross(n, u);
                for (int corner = 0; corner < 4; corner++)
                {
                    float su = corner is 0 or 3 ? -1f : 1f;
                    float sv = corner is 0 or 1 ? -1f : 1f;
                    Vector3 p = n + su * u + sv * v;
                    vertices[face * 4 + corner] = Vector3.Scale(p, h);
                    meshNormals[face * 4 + corner] = n;
                }
                int b = face * 4;
                // (c1−c0)×(c2−c0) = u×v = n(바깥) — 유니티 앞면은 이 외적이 바깥을 향하는 감기다(바깥에서 보면 시계 방향).
                // 2026-12-13 까지 (0,2,1)(0,3,2) 로 감아 상자가 안팎이 뒤집혀 그려졌다(위에서 쏜 레이가 아랫면에 맞았다).
                triangles[face * 6 + 0] = b;
                triangles[face * 6 + 1] = b + 1;
                triangles[face * 6 + 2] = b + 2;
                triangles[face * 6 + 3] = b;
                triangles[face * 6 + 4] = b + 2;
                triangles[face * 6 + 5] = b + 3;
            }

            var mesh = new Mesh { vertices = vertices, normals = meshNormals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>앵커가 없는 임시 드릴카 상자(ProtoTypeGame) — 상자 가운데에 판을 깔고 그 위를 선반 면으로 쓴다.</summary>
        private Transform BuildTemporaryShelf(DrillCarSafeZone zone)
        {
            var root = new GameObject("SharedItemShelf").transform;
            root.SetParent(zone.transform, false);
            root.localPosition = new Vector3(0.1f, -zone.Size.y * 0.5f + 0.75f, 0f);

            var boardSize = new Vector3(1.4f, 0.05f, 0.4f);
            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Board";
            board.transform.SetParent(root, false);
            board.transform.localPosition = new Vector3(0f, -boardSize.y * 0.5f, 0f);
            Mesh boardMesh = BuildBoxMesh(boardSize);
            _meshes[ShopItem.None] = boardMesh;
            board.GetComponent<MeshFilter>().sharedMesh = boardMesh;
            Destroy(board.GetComponent<Collider>());
            return root;
        }
    }
}
