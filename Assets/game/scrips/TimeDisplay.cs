using UnityEngine;
using UnityEngine.UI;

namespace Assets.game.scrips
{
    // Minimal top-right UI showing in-game time (selectable 24/12 hour).
    [ExecuteAlways]
    public class TimeDisplay : MonoBehaviour
    {
        public Font font;
        public int fontSize = 18;
        public Color textColor = Color.white;
        public Vector2 padding = new Vector2(10f, 10f);

        // If true show 24-hour HH:mm, otherwise show 12-hour with AM/PM.
        public bool use24Hour = true;

        Canvas canvas;
        Text text;
        TimeOfDay timeOfDay;

        void OnEnable()
        {
            // find or create a simple UI text element
            var existing = GameObject.Find("TimeUI (generated)");
            if (existing != null)
            {
                canvas = existing.GetComponentInChildren<Canvas>();
                text = existing.GetComponentInChildren<Text>();
            }
            else
            {
                var go = new GameObject("TimeUI (generated)");
                canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                go.AddComponent<CanvasScaler>();
                go.AddComponent<GraphicRaycaster>();

                var txtGO = new GameObject("TimeText");
                txtGO.transform.SetParent(go.transform, false);
                text = txtGO.AddComponent<Text>();
                text.raycastTarget = false;

                var rt = text.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(-padding.x, -padding.y);
            }

            if (font == null)
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            text.font = font;
            text.fontSize = fontSize;
            text.color = textColor;
            text.alignment = TextAnchor.UpperRight;

            // initial attempt to find TimeOfDay. We'll retry in Update if null.
            timeOfDay = FindObjectOfType<TimeOfDay>();
            if (timeOfDay == null)
            {
                // non-generic fallback (safe across namespaces)
                timeOfDay = (TimeOfDay)FindObjectOfType(typeof(TimeOfDay));
            }
        }

        void Update()
        {
            // ensure text exists
            if (text == null)
                return;

            // if we don't have a reference yet (scene load order), try again
            if (timeOfDay == null)
            {
                timeOfDay = FindObjectOfType<TimeOfDay>();
                if (timeOfDay == null)
                    timeOfDay = (TimeOfDay)FindObjectOfType(typeof(TimeOfDay));
            }

            string display = "In-Game: --:--";

            if (timeOfDay != null)
            {
                int minutes = Mathf.Clamp(timeOfDay.MinutesOfDay, 0, 1439);
                int hh = minutes / 60;
                int mm = minutes % 60;

                if (use24Hour)
                {
                    display = $"{hh:D2}:{mm:D2}";
                }
                else
                {
                    string period = hh < 12 ? "AM" : "PM";
                    int hh12 = hh % 12;
                    if (hh12 == 0) hh12 = 12;
                    display = $"{hh12:D2}:{mm:D2} {period}";
                }
            }

            text.text = display;
        }
    }
}