// UnitView.Auras.cs
// Bagian dari UnitView (partial): aura dari unit sekutu, pemulihan, dan statistik efektif.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public partial class UnitView
    {
        // ---------------- Aura dari unit sekutu lain (radius Manhattan, default 4) ----------------
        private static readonly System.Collections.Generic.List<UnitView> s_auraSources = new System.Collections.Generic.List<UnitView>();
        private readonly System.Collections.Generic.List<AuraEffect> _receivedAuras = new System.Collections.Generic.List<AuraEffect>();
        private int _receivedAurasFrame = -1;

        /// <summary>
        /// Aura yang SEDANG mengenai unit ini: dari unit sekutu lain (bukan diri sendiri) dalam radius,
        /// kategori target cocok. Aura ber-effectName sama dari banyak sumber dihitung sekali.
        /// Hasil di-cache per frame.
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<AuraEffect> ReceivedAuras => GetReceivedAuras();

        /// <summary>Sel di map: kalau berada di dalam pembawa (berlapis pun), sel pembawa paling luar.</summary>
        public Vector2Int EffectiveCell
        {
            get
            {
                UnitView u = this;
                for (int guard = 0; guard < 8 && u.IsGarrisoned && u.Carrier != null; guard++)
                {
                    UnitView host = u.Carrier.HostUnit;
                    if (host == null) return u.Carrier.Cell;
                    u = host;
                }
                return new Vector2Int(u.gridX, u.gridY);
            }
        }

        /// <summary>Aura sekutu yang mengenai sebuah BANGUNAN di sel ini (hanya aura yang eksplisit menyebut kategori bangunan).</summary>
        public static System.Collections.Generic.List<AuraEffect> AurasForBuilding(int owner, Vector2Int cell, TargetClass primary, TargetClass? secondary)
        {
            var result = new System.Collections.Generic.List<AuraEffect>();
            foreach (UnitView source in s_auraSources)
            {
                if (source == null || source._isDying || source.owner != owner || source._definition == null || source._definition.activeEffects == null) continue;
                Vector2Int sc = source.EffectiveCell;
                int dist = Mathf.Abs(sc.x - cell.x) + Mathf.Abs(sc.y - cell.y);
                foreach (AuraEffect aura in source._definition.activeEffects)
                {
                    if (aura == null || dist > aura.radius || !aura.AppliesToBuilding(primary, secondary)) continue;
                    bool dup = false;
                    if (!string.IsNullOrEmpty(aura.effectName)) foreach (AuraEffect ex in result) if (ex.effectName == aura.effectName) { dup = true; break; }
                    if (!dup) result.Add(aura);
                }
            }
            return result;
        }

        public System.Collections.Generic.List<AuraEffect> GetReceivedAuras()
        {
            if (_receivedAurasFrame == Time.frameCount) return _receivedAuras;
            _receivedAurasFrame = Time.frameCount;
            _receivedAuras.Clear();
            if (_isDying || _definition == null) return _receivedAuras; // unit di dalam garrison manapun tetap menerima aura

            TargetClass primary = _definition.targetClass;
            TargetClass? secondary = _definition.GetSecondaryTargetClass();

            foreach (UnitView source in s_auraSources)
            {
                if (source == null || source == this || source._isDying || source.owner != owner) continue; // sumber aura di dalam bangunan/pembawa tetap bekerja
                if (source._definition == null || source._definition.activeEffects == null) continue;

                Vector2Int sc = source.EffectiveCell, mc = EffectiveCell;
                int dist = Mathf.Abs(sc.x - mc.x) + Mathf.Abs(sc.y - mc.y);
                foreach (AuraEffect aura in source._definition.activeEffects)
                {
                    if (aura == null || dist > aura.radius || !aura.AppliesToUnit(primary, secondary)) continue;

                    bool duplicate = false;
                    if (!string.IsNullOrEmpty(aura.effectName))
                        foreach (AuraEffect existing in _receivedAuras)
                            if (existing.effectName == aura.effectName) { duplicate = true; break; }
                    if (!duplicate) _receivedAuras.Add(aura);
                }
            }
            return _receivedAuras;
        }

        /// <summary>Awal giliran pemilik: heal (non-kendaraan) / repair (kendaraan) dari aura, dikali mendAffinityPercent unit ini.</summary>
        public void ApplyAuraRecovery()
        {
            if (_isDying || _definition == null) return;
            int maxHp = GetMaxHp();
            if (currentHp >= maxHp) return;

            bool isVehicle = _definition.category == UnitCategory.Vehicle;
            float raw = 0f;
            foreach (AuraEffect aura in GetReceivedAuras())
                raw += isVehicle ? aura.repairPerTurn : aura.healPerTurn;
            if (raw <= 0f) return;

            int amount = Mathf.Max(1, Mathf.RoundToInt(raw * _definition.mendAffinityPercent / 100f));
            amount = Mathf.Min(amount, maxHp - currentHp);
            if (amount <= 0) return;

            currentHp += amount;
            RefreshHealthBar();
            DamagePopup.SpawnText(transform.position, "+" + amount, DamagePopup.HealColor);
        }

        /// <summary>Awal giliran pemilik: pemulihan dari bangunan tempat unit ini digarnisun (heal non-kendaraan / mend kendaraan, x mend affinity unit).</summary>
        public void ApplyBuildingRecovery(int healRate, int mendRate, Vector3 popupPosition)
        {
            if (_isDying || _definition == null) return;
            int raw = _definition.category == UnitCategory.Vehicle ? mendRate : healRate;
            if (raw <= 0) return;

            // Diperbaiki di dalam bangunan: efek "sampai diperbaiki" (immobilize, mobility kill) hilang walau HP sudah penuh.
            if (ClearRepairableStatuses() > 0) DamagePopup.SpawnText(popupPosition, "Repaired", DamagePopup.HealColor);

            int maxHp = GetMaxHp();
            if (currentHp >= maxHp) return;

            int amount = Mathf.Max(1, Mathf.RoundToInt(raw * _definition.mendAffinityPercent / 100f));
            amount = Mathf.Min(amount, maxHp - currentHp);
            if (amount <= 0) return;

            currentHp += amount;
            RefreshHealthBar();
            DamagePopup.SpawnText(popupPosition, "+" + amount, DamagePopup.HealColor);
        }

        /// <summary>Total perubahan power (boleh desimal) dari efek status & aura.</summary>
        public float GetPowerDelta()
        {
            float d = 0f;
            foreach (var e in _statuses) d += e.data.powerDelta;
            foreach (var a in GetReceivedAuras()) d += a.powerDelta;
            return d;
        }

        /// <summary>Power efektif (power dasar + perubahan, tidak di bawah 0), boleh desimal.</summary>
        public float GetEffectivePower() => Mathf.Max(0f, (_definition != null ? _definition.power.damagePerHit : 0) + GetPowerDelta());
        public float GetSpeedDelta()
        {
            float d = 0f;
            foreach (var e in _statuses) d += e.data.speedDelta;
            foreach (var a in GetReceivedAuras()) d += a.speedDelta;
            return d;
        }

        /// <summary>Speed gerak efektif setelah efek status & aura (tidak di bawah 0).</summary>
        public float GetEffectiveSpeed() => IsImmobilized ? 0f : Mathf.Max(0f, (_definition != null ? _definition.speed : 0f) + GetSpeedDelta());

        public int GetVisionDelta()
        {
            int d = 0;
            foreach (var e in _statuses) d += e.data.visionDelta;
            foreach (var a in GetReceivedAuras()) d += a.visionDelta;
            if (!IsGarrisoned && GridMapLoader.Current != null && _definition != null)
            {
                TerrainMovementResult t = GridMapLoader.Current.GetTerrainEffectAt(new Vector2Int(gridX, gridY), _definition.category);
                if (t.canEnter) d += t.visionModifier;
            }
            return d;
        }

        /// <summary>Armor setelah efek status & aura (tidak pernah di bawah 0).</summary>
        public ArmorProfile GetEffectiveArmor()
        {
            var result = new ArmorProfile();
            if (_definition != null)
            {
                result.vsNormal = _definition.armor.vsNormal;
                result.vsExplosive = _definition.armor.vsExplosive;
            }
            foreach (var e in _statuses)
            {
                result.vsNormal += e.data.armorNormalDelta;
                result.vsExplosive += e.data.armorExplosiveDelta;
            }
            if (!IsGarrisoned && GridMapLoader.Current != null && _definition != null)
            {
                // Terrain di bawah unit (forest +1, mountain +3, trench +9/+12, dst - lihat TerrainObjectDefinition).
                TerrainMovementResult t = GridMapLoader.Current.GetTerrainEffectAt(new Vector2Int(gridX, gridY), _definition.category);
                if (t.canEnter) { result.vsNormal += t.armorModifier; result.vsExplosive += t.armorExplosiveModifier; }
            }
            foreach (var a in GetReceivedAuras())
            {
                result.vsNormal += a.armorNormalDelta;
                result.vsExplosive += a.armorExplosiveDelta;
            }
            result.vsNormal = Mathf.Max(0, result.vsNormal);
            result.vsExplosive = Mathf.Max(0, result.vsExplosive);
            return result;
        }

        public int GetEffectiveVisionRange() => Mathf.Max(0, (_definition != null ? _definition.visionRange : 0) + GetVisionDelta());
    }
}
