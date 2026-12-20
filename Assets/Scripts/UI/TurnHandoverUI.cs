// TurnHandoverUI.cs
// Serah-terima giliran untuk permainan multi-pemain (hotseat): saat giliran berpindah ke pemain manusia lain, peta DITUTUP (layar hitam)
// dan pesan "Click to start player N (nama)'s turn" ditampilkan lewat NoticeDialogUI. Setelah OK ditekan, peta terbuka.
// Dipanggil langsung dari TurnManager (tidak perlu komponen di scene). Hanya aktif kalau ada >= 2 pemain manusia; bot tidak mendapat layar ini.

using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public static class TurnHandoverUI
    {
        public static string messageFormat = "Click to start player {0}{1}'s turn";
        public static Color backgroundColor = Color.black;

        private static GameObject s_cover;

        public static bool IsShowing => s_cover != null && s_cover.activeSelf;

        public static void NotifyTurnStart(int owner)
        {
            SessionData s = GameSession.Current;
            if (s == null || s.players == null || owner < 0 || owner >= s.players.Count || s.players[owner] == null || s.players[owner].isBot) return;
            int humans = 0;
            foreach (PlayerSetup p in s.players) if (p != null && !p.isBot) humans++;
            if (humans < 2) return;

            var notice = Object.FindAnyObjectByType<NoticeDialogUI>();
            if (notice == null || notice.panelRoot == null) { Debug.LogWarning("[TurnHandoverUI] NoticeDialogUI tidak ditemukan di scene, layar serah-terima giliran dilewati."); return; }

            ShowCover(notice);
            string custom = GameSession.CustomName(owner);
            string msg = string.Format(messageFormat, owner + 1, string.IsNullOrEmpty(custom) ? "" : " (" + custom + ")");
            notice.Show(msg, HideCover, true);
            Debug.Log($"[TurnHandoverUI] Giliran pemain {owner + 1}: dialog terbuka = {notice.IsOpen}");
        }

        private static void ShowCover(NoticeDialogUI notice)
        {
            Canvas root = ModalBlocker.TopCanvas(notice.panelRoot.transform);
            if (root == null) return;
            if (s_cover == null || s_cover.transform.parent != root.transform)
            {
                if (s_cover != null) Object.Destroy(s_cover);
                // Pakai mekanisme yang sama dengan ModalBlocker (Canvas override di dalam root canvas), supaya urutan terhadap dialog pasti benar.
                s_cover = new GameObject("TurnHandoverCover", typeof(RectTransform), typeof(Image), typeof(UIBlocksWorldClicks));
                s_cover.transform.SetParent(root.transform, false);
                var rt = (RectTransform)s_cover.transform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
                s_cover.GetComponent<Image>().raycastTarget = true;
                var cv = s_cover.AddComponent<Canvas>(); cv.overrideSorting = true;
                s_cover.AddComponent<GraphicRaycaster>();
                s_cover.AddComponent<Watchdog>().notice = notice;
            }
            s_cover.GetComponent<Watchdog>().notice = notice;
            s_cover.GetComponent<Canvas>().sortingOrder = root.sortingOrder + 590; // tepat di bawah blocker (+600) & dialog (+601) milik NoticeDialogUI
            s_cover.GetComponent<Image>().color = backgroundColor;
            s_cover.SetActive(true);
        }

        private static void HideCover()
        {
            if (s_cover != null) s_cover.SetActive(false);
        }

        // Pengaman anti-softlock: kalau layar hitam aktif tapi dialog tidak terbuka, layar hitam ditutup lagi.
        private sealed class Watchdog : MonoBehaviour
        {
            public NoticeDialogUI notice;
            private float _t;
            private void OnEnable() { _t = 0f; }
            private void Update()
            {
                if (notice != null && notice.IsOpen) { _t = 0f; return; }
                _t += Time.unscaledDeltaTime;
                if (_t > 0.75f)
                {
                    Debug.LogWarning("[TurnHandoverUI] Dialog serah-terima tidak terbuka; layar hitam ditutup otomatis.");
                    gameObject.SetActive(false);
                }
            }
        }
    }
}