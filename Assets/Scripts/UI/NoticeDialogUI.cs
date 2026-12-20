// NoticeDialogUI.cs
// Letakkan di: Assets/Scripts/Map/NoticeDialogUI.cs (folder mana pun di luar "Editor")
//
// Dialog pemberitahuan: sama seperti ConfirmDialogUI tapi HANYA 1 tombol (OK). Susun sendiri di Canvas:
//   panelRoot (panel dialog), messageText (TMP), okButton. Latar penuh layar pemblokir klik dibuat otomatis (ModalBlocker).
// Otomatis menampilkan pesan "riset selesai" tiap ResearchManager menyelesaikan riset (format: researchFormat, {0} = nama teknologi).
// Beberapa pesan beruntun ditampilkan satu per satu. Panggil Show("...") untuk pesan lain.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class NoticeDialogUI : MonoBehaviour
    {
        public GameObject panelRoot;
        public TMP_Text messageText;
        [SerializeField] private Button okButton;
        [Tooltip("{0} = nama teknologi yang selesai diriset. \\n = baris baru (2 baris).")]
        [SerializeField] private string researchFormat = "Research done:\n{0}";
        [Tooltip("Opsional: kosong = dicari otomatis. Setelah OK, kamera dipusatkan ke bangunan tempat riset selesai.")]
        [SerializeField] private CameraController cameraController;

        private struct Notice { public string message; public BuildingView focus; public System.Action onClosed; }

        private readonly ModalBlocker _blocker = new ModalBlocker { alwaysOverride = true, sortingBoost = 600 }; // di atas semua panel lain
        private bool _wantOpen;
        private readonly Queue<Notice> _pending = new Queue<Notice>();
        private Notice _current;
        private ResearchManager _research;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        private void Awake()
        {
            if (okButton != null) okButton.onClick.AddListener(OnOk);
            if (panelRoot != null)
            {
                if (panelRoot.GetComponent<UIBlocksWorldClicks>() == null) panelRoot.AddComponent<UIBlocksWorldClicks>();
                if (!_wantOpen) panelRoot.SetActive(false); // Awake bisa berjalan saat panel pertama kali dibuka
            }
        }

        private void Start()
        {
            _research = ResearchManager.Instance;
            if (_research != null) _research.OnResearchCompleted += OnResearchCompleted;
        }

        private void OnDestroy()
        {
            if (_research != null) _research.OnResearchCompleted -= OnResearchCompleted;
        }

        private void OnResearchCompleted(int owner, TechnologyDefinition tech, BuildingView building)
        {
            string text = string.Format(researchFormat.Replace("\\n", "\n"), tech != null ? tech.GetDisplayName() : "?");
            Enqueue(new Notice { message = text, focus = building });
        }

        /// <summary>Pesan umum (tanpa fokus kamera).</summary>
        public void Show(string message) => Enqueue(new Notice { message = message });

        /// <summary>Pesan umum + callback saat ditutup. priority = true: tampil lebih dulu dari antrean yang menunggu.</summary>
        public void Show(string message, System.Action onClosed, bool priority = false)
        {
            var n = new Notice { message = message, onClosed = onClosed };
            if (IsOpen && priority)
            {
                var rest = new List<Notice>(_pending); _pending.Clear(); _pending.Enqueue(n); foreach (Notice r in rest) _pending.Enqueue(r);
            }
            else Enqueue(n);
        }

        // Beberapa pemberitahuan bersamaan ditampilkan satu per satu.
        private void Enqueue(Notice n)
        {
            if (IsOpen) { _pending.Enqueue(n); return; }
            Display(n);
        }

        private void Display(Notice n)
        {
            _current = n;
            if (messageText != null) messageText.text = n.message;
            _wantOpen = true;
            if (panelRoot != null) { panelRoot.SetActive(true); _blocker.Show(panelRoot); }
        }

        private void OnOk()
        {
            _blocker.Hide();
            _wantOpen = false;
            if (panelRoot != null) panelRoot.SetActive(false);

            if (_current.focus != null)
            {
                if (cameraController == null) cameraController = SceneRefs.CameraCtrl;
                if (cameraController != null) cameraController.FocusOn(_current.focus.transform.position);
            }
            System.Action closed = _current.onClosed;
            _current = default;
            if (closed != null) closed();
            if (_pending.Count > 0) Display(_pending.Dequeue());
        }
    }
}