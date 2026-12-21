// BottomPanelUI.Production.cs
// Bagian dari BottomPanelUI (partial): produksi / riset (antrean ProductionQueue).

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public partial class BottomPanelUI
    {
        // ---------------- Produksi / riset (slot yang sama, antrean ProductionQueue) ----------------
        private void RefreshProduction()
        {
            if (_building == null) return;
            if (_queue != null)
            {
                int owner = _building.owner;
                Sprite s1 = _queue.CurrentTech != null ? _queue.CurrentTech.icon : (_queue.Current != null ? _queue.Current.GetSpriteForOwner(owner) : null);
                string t1 = _queue.HasCurrent ? string.Format(_queue.IsResearching ? researchTurnsFormat : turnsFormat, _queue.TurnsRemaining) : "";
                SetSlot(slot1Icon, slot1TurnsText, s1, t1, slot1IconSize);

                Sprite s2 = _queue.NextTech != null ? _queue.NextTech.icon : (_queue.Next != null ? _queue.Next.GetSpriteForOwner(owner) : null);
                SetSlot(slot2Icon, null, s2, "", slot2IconSize);
                if (slot2Button != null) slot2Button.interactable = true;
            }
            RefreshProducingTexts();
            RebuildContents();
            UpdateSections();
        }

        private void RefreshProducingTexts()
        {
            string name = idleNameString, turns = idleTurnsString, title = nowProducingString;
            bool blocked = false;
            if (_queue != null && _queue.CurrentTech != null)
            {
                name = _queue.CurrentTech.GetDisplayName();
                turns = string.Format(remainingFormat, _queue.TurnsRemaining);
                title = nowResearchingString;
                if (_queue.IsBlocked) { turns = garrisonFullText; blocked = true; }
            }
            else if (_queue != null && _queue.Current != null)
            {
                name = _queue.Current.GetDisplayName();
                turns = string.Format(remainingFormat, _queue.TurnsRemaining);
                if (_building != null && _building.IsUnderConstruction) { turns = completeBuildingFirstText; blocked = true; }
                else if (_queue.ShowsStopped) { turns = _queue.BlockedByFullGarrison ? garrisonFullText : unitCapText; blocked = true; }
            }
            if (nowProducingLabel != null) nowProducingLabel.text = title;
            if (producingNameText != null) producingNameText.text = name;
            if (producingTurnsText != null)
            {
                if (!_turnsColorCaptured) { _turnsColorCaptured = true; _turnsDefaultColor = producingTurnsText.color; }
                producingTurnsText.text = turns;
                producingTurnsText.color = blocked ? blockedColor : _turnsDefaultColor;
            }
            if (clearProductionButton != null) clearProductionButton.interactable = _queue != null && _queue.HasCurrent;
        }

        private void SetSlot(Image icon, TMP_Text turns, Sprite sprite, string turnsString, float size)
        {
            if (icon != null)
            {
                icon.sprite = sprite;
                // Jangan matikan Image kalau itu latar/targetGraphic tombolnya (tombol jadi tak bisa diklik / hilang).
                var owningBtn = icon.GetComponentInParent<Button>();
                bool isTarget = owningBtn != null && owningBtn.targetGraphic == icon;
                icon.enabled = sprite != null || isTarget;
                if (isTarget && sprite == null) icon.color = new Color(icon.color.r, icon.color.g, icon.color.b, 0f);
                else if (isTarget) icon.color = new Color(icon.color.r, icon.color.g, icon.color.b, 1f);
                icon.raycastTarget = false;
                UnitIconUtility.ApplyIconSize(icon, size > 0f ? size : iconSize);
            }
            if (turns != null) turns.text = turnsString;
        }

        private void OnClearProduction()
        {
            if (_building == null || !IsOwn() || _queue == null || !_queue.HasCurrent) return;
            if (confirmDialog != null) confirmDialog.Show(_queue.IsResearching ? cancelResearchMessage : cancelProductionMessage, DoClearProduction);
            else DoClearProduction();
        }

        private void DoClearProduction()
        {
            if (_building == null || _queue == null) return;
            _queue.ClearAll();
        }

        // Mengganti kotak 1 yang sudah berjalan beberapa giliran perlu konfirmasi; kotak 2 (antri) tidak.
        // Daftar pilihan TETAP terbuka sampai pilihan benar-benar diterapkan: kalau perlu konfirmasi (mengganti kotak 1 yang sudah
        // berjalan = progress hilang), panel baru ditutup setelah "Ya"; "Batal" membiarkan daftar tetap tampil.
        private void ApplyPick(ProductionQueue q, int slot, System.Action apply)
        {
            System.Action done = () => { apply(); if (unitPicker != null) unitPicker.Close(); };
            if (slot == 0 && q != null && q.InProgress && confirmDialog != null) confirmDialog.Show(replaceInProgressMessage, done);
            else done();
        }

        private void OpenPicker(int slot)
        {
            if (_building == null || unitPicker == null || !IsOwn()) return;
            _queue = _queue != null ? _queue : ProductionQueue.GetOrCreate(_building.gameObject);

            bool canProduce = _building.Definition != null && _building.Definition.canProduceUnits && !ScenarioRules.ProductionDisabled;
            List<UnitDefinition> options = new List<UnitDefinition>();
            if (canProduce)
                options = gameRules != null
                    ? gameRules.GetProducibleUnits(_building.owner, _building.typeId)
                    : (database != null ? database.GetProducibleUnits(null, _building.typeId) : options);

            ProductionQueue q = _queue;
            BuildingView pb = _building;
            List<TechnologyDefinition> techs = database != null && !ScenarioRules.ProductionDisabled ? FilterTechs(database.GetResearchableTechnologies(pb.typeId), pb.owner) : null;
            System.Func<UnitDefinition, bool> pickable = unit => ResearchManager.IsUnitUnlocked(unit, pb.owner) && (gameRules == null || !gameRules.IsUniqueLocked(pb.owner, unit) && !gameRules.IsUniqueInProduction(pb.owner, unit));
            UnitDefinition last = LastProductionPick.Get(pb.owner, options);
            if (last != null && !pickable(last)) last = null;
            unitPicker.OpenPicker(pickerTitle, options, def => { LastProductionPick.Set(pb.owner, def); ApplyPick(q, slot, () => q.Select(slot, def)); }, pb.owner,
                techs,
                tech => ApplyPick(q, slot, () => q.SelectTech(slot, tech)),
                tech => ResearchManager.Instance != null && ResearchManager.Instance.CanStart(pb, tech),
                options.Count == 0,
                pickable,
                tech => ResearchManager.Instance != null ? ResearchManager.Instance.GetSlotBlockReason(pb, tech) : "",
                last);
        }

        /// <summary>Tahan tombol produksi: pakai unit pilihan terakhir pemain kalau masih valid. False = tidak valid (daftar dibuka seperti biasa).</summary>
        private bool TryQuickPick(int slot)
        {
            if (_building == null || !IsOwn() || _building.Definition == null || !_building.Definition.canProduceUnits || ScenarioRules.ProductionDisabled) return false;
            _queue = _queue != null ? _queue : ProductionQueue.GetOrCreate(_building.gameObject);
            BuildingView pb = _building;
            List<UnitDefinition> options = gameRules != null ? gameRules.GetProducibleUnits(pb.owner, pb.typeId) : (database != null ? database.GetProducibleUnits(null, pb.typeId) : null);
            UnitDefinition last = LastProductionPick.Get(pb.owner, options);
            if (last == null) return false;
            if (!ResearchManager.IsUnitUnlocked(last, pb.owner)) return false;
            if (gameRules != null && (gameRules.IsUniqueLocked(pb.owner, last) || gameRules.IsUniqueInProduction(pb.owner, last))) return false;
            ProductionQueue q = _queue;
            ApplyPick(q, slot, () => q.Select(slot, last));
            return true;
        }

        private int _holdSlot = -1; private float _holdStart; private bool _holdDone;
        [Tooltip("Lama menahan tombol produksi (detik) untuk memakai unit pilihan terakhir.")]
        [SerializeField] private float holdSeconds = 0.45f;

        // Teknologi yang ditampilkan: industry level prasyaratnya sudah dimiliki (seperti unit) dan, kalau teknologi itu upgrade unit,
        // setidaknya satu unitnya milik faksi pemain (teknologi tanpa upgrade unit = umum).
        private List<TechnologyDefinition> FilterTechs(List<TechnologyDefinition> all, int owner)
        {
            var result = new List<TechnologyDefinition>();
            FactionDefinition faction = gameRules != null ? gameRules.GetFaction(owner) : null;
            foreach (TechnologyDefinition t in all)
            {
                if (t == null) continue;
                bool hidden = false;
                if (t.prerequisiteTechnologies != null && ResearchManager.Instance != null)
                    foreach (TechnologyDefinition pre in t.prerequisiteTechnologies)
                        if (pre != null && pre.isIndustryLevel && !ResearchManager.Instance.Has(owner, pre)) { hidden = true; break; }
                if (hidden) continue;
                if (faction != null && !faction.OwnsTechnology(t, gameRules != null ? gameRules.database : null)) continue;
                result.Add(t);
            }
            return result;
        }
    }
}
