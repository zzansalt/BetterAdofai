using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BetterAdofai.UI
{
    /// <summary>
    /// 인게임 UGUI Canvas를 단일 루트로 관리하고 모듈별 오버레이 컨테이너를 제공합니다.
    /// </summary>
    public sealed class OverlayManager
    {
        private GameObject _canvasObject;
        private RectTransform _canvasRect;
        private readonly Dictionary<string, GameObject> _moduleRoots = new Dictionary<string, GameObject>();

        public RectTransform CreateModuleRoot(string moduleId)
        {
            EnsureCanvas();
            DestroyModuleRoot(moduleId);

            var rootObj = new GameObject($"Module_{moduleId}", typeof(RectTransform));
            rootObj.transform.SetParent(_canvasRect, false);

            var rect = rootObj.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            _moduleRoots[moduleId] = rootObj;
            return rect;
        }

        public void DestroyModuleRoot(string moduleId)
        {
            if (!_moduleRoots.TryGetValue(moduleId, out var rootObj))
            {
                return;
            }

            _moduleRoots.Remove(moduleId);
            if (rootObj != null)
            {
                Object.Destroy(rootObj);
            }
        }

        public void Dispose()
        {
            _moduleRoots.Clear();
            if (_canvasObject != null)
            {
                Object.Destroy(_canvasObject);
                _canvasObject = null;
                _canvasRect = null;
            }
        }

        private void EnsureCanvas()
        {
            if (_canvasObject != null)
            {
                return;
            }

            _canvasObject = new GameObject("BetterAdofai_OverlayCanvas");
            Object.DontDestroyOnLoad(_canvasObject);

            var canvas = _canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;

            var scaler = _canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // 평소에는 클릭을 통과시키고, 위치 편집 모드 등 모달 오버레이에서만 활성화합니다.
            var raycaster = _canvasObject.AddComponent<GraphicRaycaster>();
            raycaster.enabled = false;

            _canvasRect = _canvasObject.GetComponent<RectTransform>();
        }
    }
}
