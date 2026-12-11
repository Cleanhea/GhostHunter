using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostHunter.Gameplay.Interaction
{
    /// <summary>
    /// 클래식 목재 야구 배트(4 서브메시: 0=우드 배럴·노브, 1=검정 테이핑 그립, 2=크림슨 포인트 띠,
    /// 3=황동/금색 링)의 3D 선반(lathe) 메시와 우드 그레인 텍스처를 절차적으로 생성한다.
    /// <para>
    /// 실제 런타임·빌드는 저장된 <c>Assets/Mesh/Tools/SM_BaseballBat.asset</c> 과
    /// <c>Assets/Materials/Tools/M_BaseballBat_*.mat</c> 을 기본 사용하고,
    /// 에셋이 비어 있는 단독 테스트나 드릴카 선반 배치용 메시에서는 이 빌더를 폴백으로 쓴다.
    /// </para>
    /// </summary>
    public static class BaseballBatMeshBuilder
    {
        public const int SubmeshWood = 0;
        public const int SubmeshGrip = 1;
        public const int SubmeshCrimson = 2;
        public const int SubmeshGold = 3;
        public const int SubmeshCount = 4;
        public const int RadialSegments = 24;
        public const float StandardLength = 0.78f;

        private readonly struct RingStation
        {
            public readonly float Y;
            public readonly float Radius;
            public readonly int Submesh;
            public readonly bool HardSeam;

            public RingStation(float y, float radius, int submesh, bool hardSeam = false)
            {
                Y = y;
                Radius = radius;
                Submesh = submesh;
                HardSeam = hardSeam;
            }
        }

        // 원점 (0, 0, 0) = 오른손 그립 하단 기준, +Y 로 배럴 끝(+0.728m), -Y 로 노브(-0.052m). 총 길이 0.78m.
        private static readonly RingStation[] Profile =
        {
            // 목재 노브(Pommel Knob)
            new(-0.052f, 0.0145f, SubmeshWood, true),
            new(-0.049f, 0.0225f, SubmeshWood),
            new(-0.042f, 0.0248f, SubmeshWood),
            new(-0.032f, 0.0244f, SubmeshWood),
            new(-0.022f, 0.0205f, SubmeshWood),
            new(-0.014f, 0.0156f, SubmeshWood, true),

            // 검정 리브드 테이핑 그립(9단 미세 겹침 굴곡)
            new(-0.012f, 0.0163f, SubmeshGrip, true),
            new(0.014f, 0.0170f, SubmeshGrip),
            new(0.026f, 0.0161f, SubmeshGrip),
            new(0.052f, 0.0172f, SubmeshGrip),
            new(0.064f, 0.0163f, SubmeshGrip),
            new(0.090f, 0.0174f, SubmeshGrip),
            new(0.102f, 0.0166f, SubmeshGrip),
            new(0.128f, 0.0177f, SubmeshGrip),
            new(0.140f, 0.0169f, SubmeshGrip),
            new(0.166f, 0.0180f, SubmeshGrip),
            new(0.178f, 0.0173f, SubmeshGrip),
            new(0.204f, 0.0184f, SubmeshGrip),
            new(0.216f, 0.0177f, SubmeshGrip),
            new(0.234f, 0.0186f, SubmeshGrip, true),

            // 그립 칼라 포인트 링(금색 - 크림슨 - 금색)
            new(0.236f, 0.0194f, SubmeshGold, true),
            new(0.246f, 0.0196f, SubmeshGold, true),
            new(0.247f, 0.0198f, SubmeshCrimson, true),
            new(0.267f, 0.0208f, SubmeshCrimson, true),
            new(0.268f, 0.0211f, SubmeshGold, true),
            new(0.277f, 0.0214f, SubmeshGold, true),

            // 우드 테이퍼(부드러운 3차 곡선 팽창)
            new(0.278f, 0.0209f, SubmeshWood, true),
            new(0.305f, 0.0222f, SubmeshWood),
            new(0.338f, 0.0242f, SubmeshWood),
            new(0.372f, 0.0268f, SubmeshWood),
            new(0.408f, 0.0298f, SubmeshWood),
            new(0.445f, 0.0328f, SubmeshWood),
            new(0.482f, 0.0352f, SubmeshWood),
            new(0.518f, 0.0367f, SubmeshWood, true),

            // 배럴 바시티 띠(금색 - 크림슨 - 금색)
            new(0.519f, 0.0372f, SubmeshGold, true),
            new(0.527f, 0.0375f, SubmeshGold, true),
            new(0.528f, 0.0377f, SubmeshCrimson, true),
            new(0.556f, 0.0384f, SubmeshCrimson, true),
            new(0.557f, 0.0387f, SubmeshGold, true),
            new(0.565f, 0.0389f, SubmeshGold, true),

            // 스위트스팟 배럴 & 프로 컵드(Cupped) 팁
            new(0.566f, 0.0387f, SubmeshWood, true),
            new(0.605f, 0.0394f, SubmeshWood),
            new(0.645f, 0.0397f, SubmeshWood),
            new(0.682f, 0.0390f, SubmeshWood),
            new(0.704f, 0.0368f, SubmeshWood),
            new(0.719f, 0.0315f, SubmeshWood),
            new(0.727f, 0.0225f, SubmeshWood),
            new(0.728f, 0.0165f, SubmeshWood, true),
            new(0.720f, 0.0085f, SubmeshWood),
        };

        /// <summary>손에 쥐는 표준 방향(+Y 축, 총 0.78m) 야구 배트 메시를 만든다.</summary>
        public static Mesh BuildMesh(string name = "SM_BaseballBat", float uniformScale = 1f)
            => BuildInternal(name, uniformScale, horizontalCentered: false);

        /// <summary>드릴카 선반 위에 가로(+X)로 눕혀 놓는 중심 정렬 배트 메시를 만든다.</summary>
        public static Mesh BuildShelfMesh(float targetLength, string name = "SM_BaseballBat_Shelf")
            => BuildInternal(name, Mathf.Max(0.1f, targetLength) / StandardLength, horizontalCentered: true);

        /// <summary>따뜻한 애쉬/히코리 우드 그레인 알베도 텍스처(반복 가능)를 생성한다.</summary>
        public static Texture2D BuildWoodGrainTexture(int size = 256)
        {
            int resolution = Mathf.Clamp(size, 64, 512);
            var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, mipChain: true)
            {
                name = "T_BaseballBat_Wood",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color32[resolution * resolution];
            Color lightAsh = new(0.84f, 0.63f, 0.38f, 1f);
            Color warmOak = new(0.66f, 0.43f, 0.22f, 1f);
            Color darkGrain = new(0.39f, 0.23f, 0.11f, 1f);
            Color toastedTip = new(0.46f, 0.28f, 0.14f, 1f);

            for (int y = 0; y < resolution; y++)
            {
                float v = y / (float)(resolution - 1);
                for (int x = 0; x < resolution; x++)
                {
                    float u = x / (float)resolution;
                    // 원주(u) 방향 이음새가 없도록 sin/cos 주기 좌표로 노이즈를 샘플링한다.
                    float angle = u * Mathf.PI * 2f;
                    float nx = Mathf.Cos(angle) * 1.4f + 4.2f;
                    float nz = Mathf.Sin(angle) * 1.4f + 4.2f;

                    float warp = Mathf.PerlinNoise(nx * 1.2f, v * 2.2f + 1.3f) * 2.4f
                        + Mathf.PerlinNoise(nz * 2.1f, v * 5.0f + 7.1f) * 0.65f;
                    float rings = Mathf.Sin((nx * 3.8f + nz * 1.6f + warp) * Mathf.PI);
                    float grain = Mathf.Pow(0.5f + 0.5f * rings, 2.2f);
                    float fineFiber = Mathf.PerlinNoise(nx * 14f, v * 3.5f + 11.7f) * 0.14f;

                    Color baseWood = Color.Lerp(warmOak, lightAsh, Mathf.Clamp01(grain + fineFiber - 0.07f));
                    float darkLine = Mathf.Pow(1f - grain, 4.5f) * 0.52f;
                    baseWood = Color.Lerp(baseWood, darkGrain, darkLine);

                    // 스위트스팟 상단으로 갈수록 은은하게 불로 그을린(flamed ash) 톤을 얹는다.
                    float toast = Mathf.SmoothStep(0.52f, 0.96f, v) * 0.32f;
                    baseWood = Color.Lerp(baseWood, toastedTip, toast);
                    baseWood.a = 1f;
                    pixels[y * resolution + x] = baseWood;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: false);
            return texture;
        }

        /// <summary>에셋 머티리얼이 배선되지 않았을 때(단독 테스트 등) 쓸 4종 런타임 머티리얼을 만든다.</summary>
        public static Material[] CreateRuntimeMaterials(out Texture2D ownedWoodTexture)
        {
            ownedWoodTexture = BuildWoodGrainTexture(128);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");

            Material wood = MakeMaterial(shader, "M_BaseballBat_Wood_Runtime", new Color(0.86f, 0.68f, 0.45f, 1f), 0f, 0.48f, ownedWoodTexture);
            Material grip = MakeMaterial(shader, "M_BaseballBat_Grip_Runtime", new Color(0.11f, 0.12f, 0.14f, 1f), 0f, 0.18f, null);
            Material crimson = MakeMaterial(shader, "M_BaseballBat_Crimson_Runtime", new Color(0.74f, 0.13f, 0.15f, 1f), 0.08f, 0.55f, null);
            Material gold = MakeMaterial(shader, "M_BaseballBat_Gold_Runtime", new Color(0.86f, 0.66f, 0.24f, 1f), 0.78f, 0.70f, null);
            return new[] { wood, grip, crimson, gold };
        }

        private static Material MakeMaterial(
            Shader shader,
            string name,
            Color color,
            float metallic,
            float smoothness,
            Texture2D albedo)
        {
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", color);
            if (mat.HasProperty("_BaseMap") && albedo != null)
                mat.SetTexture("_BaseMap", albedo);
            if (mat.HasProperty("_MainTex") && albedo != null)
                mat.SetTexture("_MainTex", albedo);
            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private static Mesh BuildInternal(string name, float uniformScale, bool horizontalCentered)
        {
            var vertices = new List<Vector3>(2048);
            var normals = new List<Vector3>(2048);
            var uvs = new List<Vector2>(2048);
            var submeshTris = new List<int>[SubmeshCount];
            for (int s = 0; s < SubmeshCount; s++)
                submeshTris[s] = new List<int>(1024);

            float minY = Profile[0].Y;
            float maxY = Profile[Profile.Length - 1].Y;
            for (int i = 0; i < Profile.Length; i++)
            {
                if (Profile[i].Y < minY) minY = Profile[i].Y;
                if (Profile[i].Y > maxY) maxY = Profile[i].Y;
            }
            float centerY = (minY + maxY) * 0.5f;
            float invSpan = 1f / Mathf.Max(1e-4f, maxY - minY);

            // 프로파일 각 스테이션의 스무드 법선(원주 단면 기준 r·y 성분)을 미리 구한다.
            var smoothRadial = new Vector2[Profile.Length];
            for (int i = 0; i < Profile.Length; i++)
            {
                Vector2 tangent = Vector2.zero;
                if (i > 0 && !Profile[i].HardSeam)
                {
                    Vector2 prev = new Vector2(Profile[i].Radius - Profile[i - 1].Radius, Profile[i].Y - Profile[i - 1].Y);
                    if (prev.sqrMagnitude > 1e-10f)
                        tangent += prev.normalized;
                }
                if (i < Profile.Length - 1 && !Profile[i + 1].HardSeam)
                {
                    Vector2 next = new Vector2(Profile[i + 1].Radius - Profile[i].Radius, Profile[i + 1].Y - Profile[i].Y);
                    if (next.sqrMagnitude > 1e-10f)
                        tangent += next.normalized;
                }

                if (tangent.sqrMagnitude < 1e-10f)
                    tangent = Vector2.up;
                tangent.Normalize();
                // 외향 단면 법선: (dy, -dr) — 위로 올라갈수록 +r(바깥쪽), 반지름이 커지면 -y(아래쪽), 작아지면 +y(위쪽).
                smoothRadial[i] = new Vector2(tangent.y, -tangent.x).normalized;
            }

            // 구간별 띠 생성
            for (int s = 0; s < Profile.Length - 1; s++)
            {
                RingStation a = Profile[s];
                RingStation b = Profile[s + 1];
                int submesh = a.Submesh;
                bool hardBand = a.HardSeam || b.HardSeam || a.Submesh != b.Submesh;

                Vector2 bandTangent = new Vector2(b.Radius - a.Radius, b.Y - a.Y);
                Vector2 bandNormal = bandTangent.sqrMagnitude > 1e-10f
                    ? new Vector2(bandTangent.y, -bandTangent.x).normalized
                    : Vector2.right;

                Vector2 nA = hardBand ? bandNormal : smoothRadial[s];
                Vector2 nB = hardBand ? bandNormal : smoothRadial[s + 1];

                int ringStartA = vertices.Count;
                AddRing(vertices, normals, uvs, a.Y, a.Radius, nA, (a.Y - minY) * invSpan, uniformScale, centerY, horizontalCentered);
                int ringStartB = vertices.Count;
                AddRing(vertices, normals, uvs, b.Y, b.Radius, nB, (b.Y - minY) * invSpan, uniformScale, centerY, horizontalCentered);

                List<int> tris = submeshTris[submesh];
                for (int seg = 0; seg < RadialSegments; seg++)
                {
                    int a0 = ringStartA + seg;
                    int a1 = ringStartA + seg + 1;
                    int b0 = ringStartB + seg;
                    int b1 = ringStartB + seg + 1;

                    // 바깥쪽 시계 방향 감기: (a0, b0, a1) 및 (b0, b1, a1)
                    tris.Add(a0);
                    tris.Add(b0);
                    tris.Add(a1);

                    tris.Add(b0);
                    tris.Add(b1);
                    tris.Add(a1);
                }
            }

            // 하단 노브 캡(-Y 외향)
            AddEndCap(
                vertices, normals, uvs, submeshTris[Profile[0].Submesh],
                y: Profile[0].Y,
                centerYTip: Profile[0].Y - 0.002f,
                radius: Profile[0].Radius,
                outwardUp: false,
                vCoord: 0f,
                uniformScale, centerY, horizontalCentered);

            // 상단 컵드 배럴 캡(+Y 외향, 살짝 오목하게 들어간 프로 배트 끝면)
            RingStation last = Profile[Profile.Length - 1];
            AddEndCap(
                vertices, normals, uvs, submeshTris[last.Submesh],
                y: last.Y,
                centerYTip: last.Y - 0.004f,
                radius: last.Radius,
                outwardUp: true,
                vCoord: 1f,
                uniformScale, centerY, horizontalCentered);

            var mesh = new Mesh
            {
                name = name,
                indexFormat = IndexFormat.UInt16,
                subMeshCount = SubmeshCount,
            };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            for (int s = 0; s < SubmeshCount; s++)
                mesh.SetTriangles(submeshTris[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddRing(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            float y,
            float radius,
            Vector2 profileNormal,
            float v,
            float scale,
            float centerY,
            bool horizontalCentered)
        {
            for (int i = 0; i <= RadialSegments; i++)
            {
                float u = i / (float)RadialSegments;
                float theta = u * Mathf.PI * 2f;
                float cos = Mathf.Cos(theta);
                float sin = Mathf.Sin(theta);

                Vector3 pos = new Vector3(radius * cos, y, radius * sin);
                Vector3 norm = new Vector3(profileNormal.x * cos, profileNormal.y, profileNormal.x * sin).normalized;
                vertices.Add(TransformPoint(pos, scale, centerY, horizontalCentered));
                normals.Add(TransformNormal(norm, horizontalCentered));
                uvs.Add(new Vector2(u, v));
            }
        }

        private static void AddEndCap(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> tris,
            float y,
            float centerYTip,
            float radius,
            bool outwardUp,
            float vCoord,
            float scale,
            float centerY,
            bool horizontalCentered)
        {
            Vector3 capNormal = outwardUp ? Vector3.up : Vector3.down;
            Vector3 transformedNormal = TransformNormal(capNormal, horizontalCentered);

            int centerIndex = vertices.Count;
            vertices.Add(TransformPoint(new Vector3(0f, centerYTip, 0f), scale, centerY, horizontalCentered));
            normals.Add(transformedNormal);
            uvs.Add(new Vector2(0.5f, vCoord));

            int rimStart = vertices.Count;
            for (int i = 0; i <= RadialSegments; i++)
            {
                float u = i / (float)RadialSegments;
                float theta = u * Mathf.PI * 2f;
                Vector3 pos = new Vector3(radius * Mathf.Cos(theta), y, radius * Mathf.Sin(theta));
                vertices.Add(TransformPoint(pos, scale, centerY, horizontalCentered));
                normals.Add(transformedNormal);
                uvs.Add(new Vector2(u, vCoord));
            }

            for (int seg = 0; seg < RadialSegments; seg++)
            {
                int r0 = rimStart + seg;
                int r1 = rimStart + seg + 1;
                if (outwardUp)
                {
                    // +Y 외향: (center, r1, r0)
                    tris.Add(centerIndex);
                    tris.Add(r1);
                    tris.Add(r0);
                }
                else
                {
                    // -Y 외향: (center, r0, r1)
                    tris.Add(centerIndex);
                    tris.Add(r0);
                    tris.Add(r1);
                }
            }
        }

        private static Vector3 TransformPoint(Vector3 p, float scale, float centerY, bool horizontalCentered)
        {
            if (horizontalCentered)
            {
                float centeredY = p.y - centerY;
                // 순수 강체 회전(+Y → +X, det = +1)으로 선반 위에 가로로 눕힌다.
                return new Vector3(centeredY * scale, p.z * scale, p.x * scale);
            }

            return p * scale;
        }

        private static Vector3 TransformNormal(Vector3 n, bool horizontalCentered)
        {
            return horizontalCentered
                ? new Vector3(n.y, n.z, n.x).normalized
                : n.normalized;
        }
    }
}
