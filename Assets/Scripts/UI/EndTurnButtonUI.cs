// EndTurnButtonUI.cs
// Letakkan di: Assets/Scripts/Map/EndTurnButtonUI.cs (folder mana pun di luar "Editor")
//
// Tombol End Turn (pojok kanan atas). Klik (atau hotkey TurnManager) -> dialog konfirmasi
// "Akhiri putaran?" -> kalau Ya, TurnManager.EndTurn(). Tanpa confirmDialog, langsung end turn.
// Peringatan bangunan menganggur digabung jadi satu jumlah. (Teks giliran ada di LimitsHudUI.)

using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class EndTurnButtonUI : MonoBehaviour
    {
        public TurnManager turnManager;
        public ConfirmDialogUI confirmDialog;
        public Button endTurnButton;
        public string confirmMessage = "Akhiri putaran?";
        [Tooltip("{0} = jumlah bangunan (TC + lainnya) yang tidak sedang memproduksi / meriset apa pun.")]
        public string idleWarningFormat = "Peringatan: {0} bangunan tidak sedang memproduksi apa pun.";

        private void Awake()
        {
            if (endTurnButton != null) endTurnButton.onClick.AddListener(OnClicked);
        }

        private void OnEnable()
        {
            if (turnManager != null) turnManager.OnEndTurnRequested += OnClicked;
        }

        private void OnDisable()
        {
            if (turnManager != null) turnManager.OnEndTurnRequested -= OnClicked;
        }

        private void OnClicked()
        {
            if (turnManager == null) return;
            if (confirmDialog != null && confirmDialog.IsOpen) return;
            UnusedUnitsUI.EndTurnPressed = true; // setelah End Turn ditekan sekali, tombol 'unit belum digunakan' boleh muncul (kalau ada)

            string message = confirmMessage;
            var idle = turnManager.GetIdleBuildings(turnManager.ActiveOwner);
            int idleCount = idle.Count;
            if (idleCount > 0) message += "\n" + string.Format(idleWarningFormat, idleCount);

            if (confirmDialog != null) confirmDialog.Show(message, turnManager.EndTurn);
            else turnManager.EndTurn();
        }
    }
}