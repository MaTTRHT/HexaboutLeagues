using UnityEngine;

namespace Hexabout.Leagues.Presentation
{
    /// <summary>
    /// Keeps the screen inside the device safe area (notch, rounded corners, home indicator).
    /// Anchors are driven so the rest of the layout still resolves through stretch anchors.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform rect;
        private DrivenRectTransformTracker tracker;
        private Rect lastApplied;
        private bool hasApplied;

        private void OnEnable()
        {
            rect = (RectTransform)transform;
            Apply();
        }

        private void OnDisable()
        {
            tracker.Clear();
        }

        private void OnRectTransformDimensionsChange()
        {
            Apply();
        }

        private void Apply()
        {
            Rect safeArea = Screen.safeArea;
            if (hasApplied && safeArea == lastApplied)
            {
                return;
            }

            tracker.Clear();
            lastApplied = safeArea;
            hasApplied = true;

            if (rect == null)
            {
                rect = (RectTransform)transform;
            }

            if (safeArea.x <= 0f || safeArea.width >= Screen.width && safeArea.height >= Screen.height)
            {
                // No insets: fill the parent.
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                return;
            }

            tracker.Add(this, rect, DrivenTransformProperties.Anchors);
            rect.anchorMin = new Vector2(safeArea.x / Screen.width, safeArea.y / Screen.height);
            rect.anchorMax = new Vector2(
                (safeArea.x + safeArea.width) / Screen.width,
                (safeArea.y + safeArea.height) / Screen.height);
        }
    }
}
