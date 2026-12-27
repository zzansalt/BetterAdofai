using System;
using UnityEngine;

namespace BetterAdofai.Modules.Replay
{
    /// <summary>
    /// 현재 재생 중인 리플레이 위에 다른 플레이 기록(고스트)을 월드 공간 2D 행성으로 겹쳐 표시합니다.
    /// 현재 곡 시간(songPos) 기준으로 보간해 배속·탐색·프레임 단위 이동에도 정확히 동기화됩니다.
    /// </summary>
    internal sealed class ReplayGhostOverlay
    {
        private static Sprite _circleSprite;
        private static Sprite _ringSprite;

        private ReplayData _ghost;
        private GameObject _root;
        private SpriteRenderer _pivotRenderer;
        private SpriteRenderer _orbitRenderer;
        private SpriteRenderer _ringRenderer;

        public bool Enabled { get; set; } = true;
        public bool HasGhost => _ghost != null && _ghost.Body != null && _ghost.Body.Frames != null && _ghost.Body.Frames.Count > 0;
        public ReplayData GhostData => _ghost;

        public int CurrentGhostSeqId { get; private set; }
        public float CurrentGhostAcc { get; private set; } = 100f;
        public float CurrentGhostXAcc { get; private set; } = 100f;
        public bool GhostFinished { get; private set; }

        public void Attach(ReplayData ghost)
        {
            Destroy();
            _ghost = ghost;
            if (!HasGhost)
            {
                return;
            }

            EnsureSprites();

            _root = new GameObject("BetterAdofai_ReplayGhost");
            UnityEngine.Object.DontDestroyOnLoad(_root);

            _pivotRenderer = CreatePlanetSprite("GhostPivot", _circleSprite, new Color(0.35f, 0.78f, 1.0f, 0.55f), 0.55f, 200);
            _orbitRenderer = CreatePlanetSprite("GhostOrbit", _circleSprite, new Color(1.0f, 0.48f, 0.35f, 0.65f), 0.55f, 201);
            _ringRenderer = CreatePlanetSprite("GhostRing", _ringSprite, new Color(0.88f, 0.93f, 1.0f, 0.30f), 1.0f, 199);

            Enabled = true;
        }

        public void Update(double songPos)
        {
            if (_root == null || !HasGhost)
            {
                return;
            }

            if (!Enabled)
            {
                if (_root.activeSelf)
                {
                    _root.SetActive(false);
                }
                return;
            }

            var frames = _ghost.Body.Frames;
            int count = frames.Count;

            ReplayFrame first = frames[0];
            ReplayFrame last = frames[count - 1];

            if (songPos < first.SongPos - 0.25d)
            {
                if (_root.activeSelf)
                {
                    _root.SetActive(false);
                }
                CurrentGhostSeqId = first.SeqId;
                CurrentGhostAcc = first.Acc;
                CurrentGhostXAcc = first.XAcc;
                GhostFinished = false;
                return;
            }

            if (!_root.activeSelf)
            {
                _root.SetActive(true);
            }

            Vector2 pivot;
            Vector2 orbit;

            if (songPos >= last.SongPos)
            {
                pivot = new Vector2(last.PivotX, last.PivotY);
                orbit = new Vector2(last.OrbitX, last.OrbitY);
                CurrentGhostSeqId = last.SeqId;
                CurrentGhostAcc = last.Acc;
                CurrentGhostXAcc = last.XAcc;
                GhostFinished = true;
            }
            else
            {
                int idx = FindFrameIndex(frames, songPos);
                ReplayFrame a = frames[idx];
                ReplayFrame b = idx + 1 < count ? frames[idx + 1] : a;
                double span = b.SongPos - a.SongPos;
                float t = span > 0.00001d ? Mathf.Clamp01((float)((songPos - a.SongPos) / span)) : 0f;

                // 타일 점프 구간에서는 급격한 선형 보간 대신 해당 프레임 좌표를 사용합니다.
                if (Math.Abs(b.PivotX - a.PivotX) > 4f || Math.Abs(b.PivotY - a.PivotY) > 4f)
                {
                    t = t < 0.5f ? 0f : 1f;
                }

                pivot = new Vector2(Mathf.Lerp(a.PivotX, b.PivotX, t), Mathf.Lerp(a.PivotY, b.PivotY, t));
                orbit = new Vector2(Mathf.Lerp(a.OrbitX, b.OrbitX, t), Mathf.Lerp(a.OrbitY, b.OrbitY, t));
                CurrentGhostSeqId = t < 0.5f ? a.SeqId : b.SeqId;
                CurrentGhostAcc = Mathf.Lerp(a.Acc, b.Acc, t);
                CurrentGhostXAcc = Mathf.Lerp(a.XAcc, b.XAcc, t);
                GhostFinished = false;
            }

            _pivotRenderer.transform.position = new Vector3(pivot.x, pivot.y, -0.5f);
            _orbitRenderer.transform.position = new Vector3(orbit.x, orbit.y, -0.5f);

            float radius = Vector2.Distance(pivot, orbit);
            _ringRenderer.transform.position = new Vector3(pivot.x, pivot.y, -0.45f);
            float diameter = Mathf.Max(0.2f, radius * 2f);
            _ringRenderer.transform.localScale = new Vector3(diameter, diameter, 1f);
            _ringRenderer.enabled = radius > 0.15f && radius < 8f;

            // 고스트가 사망/종료 상태면 반투명도를 낮춰 구분합니다.
            float alphaMult = GhostFinished ? 0.45f : 1f;
            _pivotRenderer.color = new Color(0.35f, 0.78f, 1.0f, 0.55f * alphaMult);
            _orbitRenderer.color = new Color(1.0f, 0.48f, 0.35f, 0.65f * alphaMult);
        }

        public void Destroy()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }

            _pivotRenderer = null;
            _orbitRenderer = null;
            _ringRenderer = null;
            _ghost = null;
            GhostFinished = false;
        }

        private SpriteRenderer CreatePlanetSprite(string name, Sprite sprite, Color color, float scale, int sortOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localScale = new Vector3(scale, scale, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = sortOrder;
            return sr;
        }

        private static int FindFrameIndex(System.Collections.Generic.List<ReplayFrame> frames, double songPos)
        {
            int lo = 0;
            int hi = frames.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (frames[mid].SongPos <= songPos)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return lo;
        }

        private static void EnsureSprites()
        {
            if (_circleSprite == null)
            {
                _circleSprite = CreateCircleSprite(64, ringOnly: false);
            }

            if (_ringSprite == null)
            {
                _ringSprite = CreateCircleSprite(96, ringOnly: true);
            }
        }

        private static Sprite CreateCircleSprite(int size, bool ringOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };

            float half = (size - 1) * 0.5f;
            float outer = half - 1.5f;
            float inner = ringOnly ? outer - 2.5f : 0f;

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha;
                    if (ringOnly)
                    {
                        float aOut = Mathf.Clamp01(outer + 1f - dist);
                        float aIn = Mathf.Clamp01(dist - inner + 1f);
                        alpha = Mathf.Min(aOut, aIn);
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(outer + 1f - dist);
                    }

                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }
    }
}
