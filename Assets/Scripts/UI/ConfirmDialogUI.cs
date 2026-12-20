// ConfirmDialogUI.cs
// Letakkan di: Assets/Scripts/Map/ConfirmDialogUI.cs (folder mana pun di luar "Editor")
//
// Dialog konfirmasi generik (Ya/Batal) yang dipakai bersama: End Turn, Kembali ke Menu, dst.
// Setup: panel di Canvas (idealnya dengan Image latar PENUH LAYAR berwarna transparan gelap di
// belakangnya, supaya klik tidak tembus ke map) berisi TMP_Text pesan + 2 Button. Drag ke field.
// Panggil: dialog.Show("End your turn?", () => ...);

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class ConfirmDialogUI : MonoBehaviour
    {
        public GameObject panelRoot;
        public TMP_Text messageText;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button cancelButton;

        private Action _onConfirm;
        private readonly ModalBlocker _blocker = new ModalBlocker { alwaysOverride = true, sortingBoost = 600 }; // di atas semua panel lain
        private bool _wantOpen;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        private void Awake()
        {
            if (confirmButton != null) confirmButton.onClick.AddListener(OnConfirmClicked);
            if (cancelButton != null) cancelButton.onClick.AddListener(Hide);
            if (panelRoot != null)
            {
                if (panelRoot.GetComponent<UIBlocksWorldClicks>() == null) panelRoot.AddComponent<UIBlocksWorldClicks>();
                if (!_wantOpen) panelRoot.SetActive(false); // Awake bisa berjalan saat panel pertama kali dibuka
            }
        }

        public void Show(string message, Action onConfirm)
        {
            _onConfirm = onConfirm;
            if (messageText != null) messageText.text = message;
            _wantOpen = true;
            if (panelRoot != null) { panelRoot.SetActive(true); _blocker.Show(panelRoot); }
        }

        public void Hide()
        {
            _onConfirm = null;
            _blocker.Hide();
            _wantOpen = false;
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void OnConfirmClicked()
        {
            Action action = _onConfirm;
            Hide();
            action?.Invoke();
        }
    }
}