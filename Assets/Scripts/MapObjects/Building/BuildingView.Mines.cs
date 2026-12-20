// BuildingView.Mines.cs
// Bagian dari BuildingView (partial): clear mines (vanishing) & sweep out.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public partial class BuildingView
    {
        // ---------------- Clear mines (vanishing) & Sweep out ----------------
        public int vanishTurnsLeft;
        [SerializeField] private int vanishOwner = -1;
        public int sweepOutTurnsLeft;

        /// <summary>Jatah serang bangunan bersenjata giliran ini (diisi ulang di awal giliran pemilik).</summary>
        public int actionsRemaining;
        public int MaxActions => _definition != null && _definition.CanAttack ? Mathf.Max(1, _definition.power.attackCount) : 0;
        public void ResetActions() { actionsRemaining = MaxActions; }

        public bool IsSweepOutActive => sweepOutTurnsLeft > 0;
        /// <summary>Icon & nama efek sweep out (dari ability) untuk ditampilkan di panel info selama efek aktif.</summary>
        public Sprite SweepOutIcon { get; private set; }
        public string SweepOutName { get; private set; }

        /// <summary>Efek vanishing: setelah N giliran pemberinya, bangunan kehilangan semua nyawa (dipakai clear mines).</summary>
        public void StartVanishing(int turns, int byOwner)
        {
            if (_isDying || vanishTurnsLeft > 0) return;
            vanishTurnsLeft = Mathf.Max(1, turns);
            vanishOwner = byOwner;
        }

        /// <summary>Sweep out: semua unit di dalam langsung terbunuh; unit yang masuk selama efek aktif juga terbunuh.</summary>
        public void StartSweepOut(int turns, int byOwner, Sprite icon = null, string effectName = null)
        {
            if (_isDying) return;
            SweepOutIcon = icon;
            SweepOutName = string.IsNullOrEmpty(effectName) ? "Sweep out" : effectName;
            sweepOutTurnsLeft = Mathf.Max(1, turns);
            _sweepOwner = byOwner;
            var gc = GetComponent<GarrisonContainer>();
            if (gc != null) gc.KillAllContents();
        }
        private int _sweepOwner = -1;

        /// <summary>Dipanggil TurnManager di awal giliran 'activeOwner': kurangi efek yang diberikan pemain itu.</summary>
        public void OnTurnStartOf(int activeOwner)
        {
            if (_isDying) return;
            if (owner == activeOwner) ResetActions();
            if (sweepOutTurnsLeft > 0 && _sweepOwner == activeOwner) sweepOutTurnsLeft--;
            if (vanishTurnsLeft > 0 && vanishOwner == activeOwner)
            {
                vanishTurnsLeft--;
                if (vanishTurnsLeft <= 0)
                {
                    GridMapLoader loader = GridMapLoader.Current;
                    TakeDamage(currentHp);
                    if (loader != null) loader.RemoveBuilding(this, new Vector2Int(gridX, gridY));
                }
            }
        }
    }
}
