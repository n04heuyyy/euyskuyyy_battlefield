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
        [SerializeField] private TurnManager turnManager;
        [SerializeField] private ConfirmDialogUI confirmDialog;
        [SerializeField] private Button endTurnButton;
        [SerializeField] private string confirmMessage = "End your turn?";
        [Tooltip("{0} = jumlah bangunan (TC + lainnya) yang tidak sedang memproduksi / meriset apa pun.")]
        [SerializeField] private string idleWarningFormat = "Warning: {0} buildings are not producing anything.";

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