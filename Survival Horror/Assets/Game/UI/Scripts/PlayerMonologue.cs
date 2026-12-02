using HorrorEngine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HorrorGame.UI
{
    public sealed class PlayerMonologue : MonoBehaviour
    {
        private GameObject surface;
        private TextMeshProUGUI label;
        private readonly Image[] ash = new Image[16];
        private const float InterruptionFade = .22f;
        private float elapsed, fadeIn, hold, fadeOut;
        private float visibility, interruptionElapsed, interruptionStart;
        private Line current;
        private Line? pending;
        private Bounds textBounds;

        private struct Line
        {
            public string Text;
            public float FadeIn, Hold, FadeOut;
            public PlayerMonologueTrigger Zone;
            public Object PersistentOwner;
            public bool WaitForClear;
        }

        internal static void ShowUntilCleared(Object owner, string text, float? holdSeconds = null)
        {
            Queue(new Line
            {
                Text = text, FadeIn = .2f, Hold = holdSeconds ?? 3f, FadeOut = 1f,
                PersistentOwner = owner, WaitForClear = !holdSeconds.HasValue
            });
        }

        internal static void Clear(Object owner)
        {
            if (!UIManager.Exists || !UIManager.Instance.TryGetComponent(out PlayerMonologue monologue)) return;
            if (monologue.pending is Line next && next.PersistentOwner == owner)
            {
                monologue.pending = null;
                monologue.interruptionElapsed = 0f;
            }
            if (monologue.current.PersistentOwner == owner) monologue.FinishLine();
        }

        public static bool Show(string text, float fadeIn = .8f, float hold = 3f, float fadeOut = 1f)
            => ShowOwned(text, fadeIn, hold, fadeOut, null);

        internal static bool ShowOwned(string text, float fadeIn, float hold, float fadeOut, PlayerMonologueTrigger owner)
            => Queue(new Line { Text = text, FadeIn = fadeIn, Hold = hold, FadeOut = fadeOut, Zone = owner });

        private static bool Queue(Line line)
        {
            if (string.IsNullOrWhiteSpace(line.Text) || !UIManager.Exists) return false;
            var manager = UIManager.Instance;
            if (!manager.TryGetComponent(out PlayerMonologue monologue))
                monologue = manager.gameObject.AddComponent<PlayerMonologue>();
            if (monologue.surface && monologue.surface.activeSelf && monologue.visibility > 0f)
            {
                if (!monologue.pending.HasValue)
                {
                    monologue.interruptionElapsed = 0f;
                    monologue.interruptionStart = monologue.visibility;
                }
                monologue.pending = line;
            }
            else
            {
                monologue.pending = null;
                monologue.StartLine(line);
            }
            return true;
        }

        internal static void Release(PlayerMonologueTrigger owner)
        {
            if (!UIManager.Exists || !UIManager.Instance.TryGetComponent(out PlayerMonologue monologue)) return;
            if (monologue.current.Zone == owner) monologue.current.Zone = null;
            if (monologue.pending is Line next && next.Zone == owner)
            {
                next.Zone = null;
                monologue.pending = next;
            }
        }

        private void StartLine(Line line)
        {
            if (!label) BuildDisplay();
            current = line;
            elapsed = visibility = 0f;
            fadeIn = Mathf.Max(.01f, line.FadeIn);
            hold = Mathf.Max(0f, line.Hold);
            fadeOut = Mathf.Max(.01f, line.FadeOut);
            GameText.SetLabel(label, line.Text);
            label.outlineColor = new Color32(24, 24, 24, 255);
            label.outlineWidth = line.PersistentOwner ? .22f : 0f;
            surface.SetActive(true);
            label.alpha = 0f;
            DrawAsh(0f, 0f);
        }

        private void FinishLine()
        {
            current = default;
            if (pending is Line next)
            {
                pending = null;
                StartLine(next);
            }
            else if (surface)
                surface.SetActive(false);
        }

        private void BuildDisplay()
        {
            surface = new GameObject("Player monologue", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = surface.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = surface.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;

            var textObject = new GameObject("Monologue text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(surface.transform, false);
            label = textObject.GetComponent<TextMeshProUGUI>();
            var rect = label.rectTransform;
            rect.anchorMin = new Vector2(.16f, .08f);
            rect.anchorMax = new Vector2(.84f, .25f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var dialogue = UIManager.Get<UIDialog>(true);
            if (dialogue && dialogue.DialogueFont) label.font = dialogue.DialogueFont;
            label.fontSize = 30f;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.Bottom;
            label.raycastTarget = false;

            for (int i = 0; i < ash.Length; i++)
            {
                var speck = new GameObject("Ash", typeof(RectTransform), typeof(Image));
                speck.transform.SetParent(rect, false);
                ash[i] = speck.GetComponent<Image>();
                ash[i].raycastTarget = false;
                ash[i].rectTransform.sizeDelta = new Vector2(2f + i % 3, 1.5f + i % 2);
                ash[i].enabled = false;
            }
        }

        private void DrawAsh(float progress, float opacity)
        {
            for (int i = 0; i < ash.Length; i++)
            {
                var speck = ash[i];
                float age = Mathf.Clamp01((progress - i % 4 * .055f) / .78f);
                speck.enabled = opacity > 0f && age > 0f && age < 1f;
                if (!speck.enabled) continue;
                float across = Mathf.Repeat(i * .618034f, 1f);
                float x = Mathf.Lerp(textBounds.min.x, textBounds.max.x, across);
                float drift = (across - .5f) * 58f + Mathf.Sin(age * 5f + i) * 7f;
                float y = Mathf.Lerp(textBounds.min.y, textBounds.max.y, (i % 5) / 5f);
                speck.rectTransform.anchoredPosition = new Vector2(x + age * drift, y + age * (13f + i % 7 * 4f));
                speck.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 37f + age * 70f);
                speck.color = new Color(.8f, .78f, .74f, Mathf.Sin(age * Mathf.PI) * .48f * opacity);
            }
        }

        private void LateUpdate()
        {
            if (!surface || !surface.activeSelf) return;
            if (PauseController.Exists && PauseController.Instance.IsPaused)
            {
                label.alpha = 0f;
                DrawAsh(0f, 0f);
                return;
            }

            textBounds = label.textBounds;
            if (pending.HasValue)
            {
                interruptionElapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(interruptionElapsed / InterruptionFade);
                visibility = interruptionStart * (1f - Mathf.SmoothStep(0f, 1f, progress));
                label.alpha = visibility;
                DrawAsh(progress, interruptionStart);
                if (progress >= 1f) FinishLine();
                return;
            }

            elapsed += Time.deltaTime;
            if (current.Zone || (current.PersistentOwner && current.WaitForClear)) elapsed = Mathf.Min(elapsed, fadeIn);
            float total = fadeIn + hold + fadeOut;
            if (elapsed >= total)
            {
                FinishLine();
                return;
            }
            float fade = Mathf.Min(elapsed / fadeIn, (total - elapsed) / fadeOut);
            visibility = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fade));
            label.alpha = visibility;
            DrawAsh(Mathf.Clamp01((elapsed - fadeIn - hold) / fadeOut), 1f);
        }

        private void OnDisable()
        {
            current = default;
            pending = null;
            if (surface) surface.SetActive(false);
        }

        private void OnDestroy()
        {
            if (surface) Destroy(surface);
        }
    }
}
