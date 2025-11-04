//using UnityEngine;
//using UnityEngine.UI;
//using System;

//namespace Assets.game.scrips
//{
//    // Creates a simple top-right UI showing system time, in-game time (12-hour AM/PM) and current biome at player.
//    [ExecuteAlways]
//    public class TimeDisplay : MonoBehaviour
//    {
//        public Font font;
//        public int fontSize = 18;
//        public Color textColor = Color.white;
//        public Vector2 padding = new Vector2(10f, 10f);

//        Canvas canvas;
//        Text text;
//        DayNightCycle dayNight;
//        hightgen generator;
//        Transform playerTransform;

//        void OnEnable()
//        {
//            var existing = GameObject.Find("TimeUI (generated)");
//            if (existing != null)
//            {
//                canvas = existing.GetComponentInChildren<Canvas>();
//                text = existing.GetComponentInChildren<Text>();
//            }
//            else
//            {
//                var go = new GameObject("TimeUI (generated)");
//                go.transform.SetParent(null);
//                canvas = go.AddComponent<Canvas>();
//                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
//                go.AddComponent<CanvasScaler>();
//                go.AddComponent<GraphicRaycaster>();

//                var txtGO = new GameObject("TimeText");
//                txtGO.transform.SetParent(go.transform, false);
//                text = txtGO.AddComponent<Text>();
//                text.raycastTarget = false;

//                var rt = text.GetComponent<RectTransform>();
//                rt.anchorMin = new Vector2(1f, 1f);
//                rt.anchorMax = new Vector2(1f, 1f);
//                rt.pivot = new Vector2(1f, 1f);
//                rt.anchoredPosition = new Vector2(-padding.x, -padding.y);
//            }

//            if (font == null)
//                font = Resources.GetBuiltinResource<Font>("Arial.ttf");

//            text.font = font;
//            text.fontSize = fontSize;
//            text.color = textColor;
//            text.alignment = TextAnchor.UpperRight;

//            dayNight = FindObjectOfType<DayNightCycle>();
//            generator = FindObjectOfType<hightgen>();

//            // try to find player
//            var pgo = GameObject.FindWithTag("Player");
//            if (pgo != null) playerTransform = pgo.transform;
//            else if (Camera.main != null) playerTransform = Camera.main.transform;
//        }

//        void Update()
//        {
//            string sys = DateTime.Now.ToLongTimeString();
//            string gameTime = "";
//            if (dayNight != null)
//            {
//                try
//                {
//                    // dayNight.timeOfDay uses HHMM format (int). Convert to 12-hour with AM/PM.
//                    int hhmm = dayNight.timeOfDay;
//                    int hh = hhmm / 100;
//                    int mm = Math.Clamp(hhmm % 100, 0, 59);
//                    string period = hh < 12 ? "AM" : "PM";
//                    int hh12 = hh % 12;
//                    if (hh12 == 0) hh12 = 12;
//                    gameTime = $"  |  In-Game: {hh12:D2}:{mm:D2} {period}";
//                }
//                catch
//                {
//                    // ignore
//                }
//            }

//            string biomeText = "";
//            if (generator != null && playerTransform != null)
//            {
//                var biome = generator.GetBiomeAt(playerTransform.position);
//                biomeText = $"  |  Biome: {biome}";
//            }

//            text.text = $"Real: {sys}{gameTime}{biomeText}";
//        }
//    }
//}