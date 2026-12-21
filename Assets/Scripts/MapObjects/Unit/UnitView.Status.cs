// UnitView.Status.cs
// Bagian dari UnitView (partial): efek status sementara + ikon efek di map.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public partial class UnitView
    {
        // ---------------- Efek status sementara (mis. Fear dari Mortar) ----------------
        private readonly System.Collections.Generic.List<ActiveStatusEffect> _statuses = new System.Collections.Generic.List<ActiveStatusEffect>();
        /// <summary>Efek untuk ditampilkan (icon map & panel). Disabled TIDAK ditampilkan sebagai icon: tandanya sprite/panel digelapkan.</summary>
        public System.Collections.Generic.IReadOnlyList<ActiveStatusEffect> ActiveStatuses
        {
            get
            {
                _visibleStatuses.Clear();
                foreach (var e in _statuses) if (e.data != null && e.data.id != StatusEffectData.DisabledId) _visibleStatuses.Add(e);
                return _visibleStatuses;
            }
        }
        private readonly System.Collections.Generic.List<ActiveStatusEffect> _visibleStatuses = new System.Collections.Generic.List<ActiveStatusEffect>();

        /// <summary>
        /// Tempelkan efek. Kalau efek ber-ID sama sudah aktif, durasinya cuma di-reset (tidak
        /// menumpuk). ownersTurnActive = true kalau efek dikenakan saat giliran pemilik unit ini
        /// sedang berjalan - giliran berjalan itu IKUT dihitung (tidak ada +1), jadi durasi 2 tampil 2.
        /// </summary>
        public void ApplyStatusEffect(StatusEffectData data, bool ownersTurnActive = false)
        {
            if (data == null || _isDying) return;
            if (data.excludeEngineers && _definition != null && _definition.IsEngineer) return;
            int turns = Mathf.Max(1, data.durationTurns); // giliran berjalan ikut dihitung begitu efek diterapkan (tampil sesuai durasi yang diisi)
            foreach (ActiveStatusEffect e in _statuses)
            {
                if (e.data.id == data.id) { e.remainingTurns = turns; return; }
            }

            int oldMax = GetMaxHp();
            _statuses.Add(new ActiveStatusEffect { data = data, remainingTurns = turns });
            int newMax = GetMaxHp();
            if (newMax > oldMax) currentHp += newMax - oldMax;
            else currentHp = Mathf.Clamp(currentHp, 1, newMax);
            if (data.healPercentOfMaxHpOnApply > 0f)
            {
                int heal = Mathf.CeilToInt(newMax * data.healPercentOfMaxHpOnApply / 100f);
                int healed = Mathf.Min(heal, newMax - currentHp);
                if (healed > 0) { currentHp += healed; DamagePopup.SpawnText(transform.position, "+" + healed, DamagePopup.HealColor); }
            }
            if (data.extraActions != 0) actionsRemaining = Mathf.Max(0, actionsRemaining + data.extraActions);
            RefreshHealthBar();
        }

        /// <summary>Dipanggil TurnManager saat giliran pemilik unit ini BERAKHIR: kurangi sisa giliran tiap efek, buang yang habis.</summary>
        public void TickStatusEffects()
        {
            bool removed = false;
            for (int i = _statuses.Count - 1; i >= 0; i--)
            {
                if (_statuses[i].data != null && _statuses[i].data.untilRepaired) continue; // permanen sampai diperbaiki
                _statuses[i].remainingTurns--;
                if (_statuses[i].remainingTurns <= 0) { _statuses.RemoveAt(i); removed = true; }
            }
            if (removed)
            {
                currentHp = Mathf.Clamp(currentHp, 1, GetMaxHp());
                actionsRemaining = Mathf.Min(actionsRemaining, GetMaxActions());
                RefreshHealthBar();
            }
        }

        // ---------------- Icon efek di pojok kiri atas kotak unit (di map) ----------------
        [Header("Icon Efek Status di Map")]
        [Tooltip("Ukuran tiap icon efek dalam satuan dunia (tidak terpengaruh skala visual unit).")]
        [SerializeField] private float statusIconWorldSize = 0.2f;
        [Tooltip("Ukuran 1 sel dalam satuan dunia - diisi otomatis oleh GridMapLoader saat unit dispawn (dari cellSize Grid).")]
        [HideInInspector] public float cellWorldSize = 1f;
        [SerializeField] private float statusIconMargin = 0.03f;
        [Tooltip("Jarak icon dari tepi ATAS sel (satuan dunia), supaya health bar di tepi atas tidak tertutup.")]
        [SerializeField] private float statusIconTopInset = 0.14f;
        [Tooltip("Icon yang dipakai di map kalau >= 2 efek aktif..")]
        public Sprite multiEffectSprite;
        /// <summary>Icon multi-efek bersama. Urutan: field per-prefab di atas -> ini (diisi dari UnitInfoPanelUI) -> GameDatabase.multiEffectSprite -> icon bawaan.</summary>
        public static Sprite SharedMultiEffectSprite;
        [Tooltip("Icon berkedip kalau sisa giliran efek <= nilai ini.")]
        [SerializeField] private int statusIconBlinkAtRemainingTurns = 1;
        [SerializeField] private float statusIconBlinkSpeed = 12f;

        private Transform _statusIconRoot;
        private readonly System.Collections.Generic.List<SpriteRenderer> _statusIcons = new System.Collections.Generic.List<SpriteRenderer>();

        private void SyncStatusIcons()
        {
            var shown = ActiveStatuses;
            int effectCount = shown.Count + GetReceivedAuras().Count;
            if (effectCount == 0 && _statusIcons.Count == 0) return;

            if (_statusIconRoot == null)
            {
                _statusIconRoot = new GameObject("StatusIcons").transform;
                _statusIconRoot.SetParent(transform, false);
            }
            // Kompensasi skala visual unit supaya icon ukurannya tetap dalam satuan dunia.
            float parentScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
            _statusIconRoot.localPosition = Vector3.zero;
            _statusIconRoot.localScale = Vector3.one / parentScale;

            // >= 2 efek (sama/berbeda) -> SATU icon "multi-efek"; 1 efek -> icon efek itu; info panel tetap menampilkan semuanya.
            if (_statusIcons.Count == 0)
            {
                var go = new GameObject("StatusIcon");
                go.transform.SetParent(_statusIconRoot, false);
                _statusIcons.Add(go.AddComponent<SpriteRenderer>());
            }
            SpriteRenderer sr = _statusIcons[0];
            sr.gameObject.SetActive(effectCount > 0);
            if (effectCount == 0) return;

            Sprite sprite;
            bool ending = false;
            if (effectCount >= 2) // >= 2 efek: SATU icon khusus multi-efek; 1 efek: icon efek itu sendiri
            {
                if (multiEffectSprite != null) sprite = multiEffectSprite;
                else if (SharedMultiEffectSprite != null) sprite = SharedMultiEffectSprite;
                else if (GridMapLoader.Current != null && GridMapLoader.Current.database != null && GridMapLoader.Current.database.multiEffectSprite != null)
                    sprite = GridMapLoader.Current.database.multiEffectSprite; // diisi di GameDatabase
                else sprite = null;
                foreach (var st in shown) if (!st.data.untilRepaired && st.remainingTurns <= statusIconBlinkAtRemainingTurns) ending = true;
            }
            else
            {
                Sprite custom = null;
                if (shown.Count == 1)
                {
                    custom = shown[0].data.icon;
                    ending = !shown[0].data.untilRepaired && shown[0].remainingTurns <= statusIconBlinkAtRemainingTurns;
                }
                else custom = GetReceivedAuras()[0].icon;

                sprite = custom;
            }
            if (sprite == null) { sr.gameObject.SetActive(false); return; } // icon efek belum diisi: tidak ada icon di map

            sr.sprite = sprite;
            sr.sortingLayerID = SpriteRenderer.sortingLayerID;
            sr.sortingOrder = SpriteRenderer.sortingOrder + 5;

            float half = cellWorldSize * 0.5f;
            float spriteWidth = Mathf.Max(0.0001f, sprite.bounds.size.x);
            float scale = statusIconWorldSize / spriteWidth;
            sr.transform.localScale = new Vector3(scale, scale, 1f);
            // Di bawah garis health bar (statusIconTopInset) supaya HP bar tidak tertutup.
            sr.transform.localPosition = new Vector3(
                -half + statusIconMargin + statusIconWorldSize * 0.5f,
                half - statusIconTopInset - statusIconWorldSize * 0.5f, 0f);

            Color c = sr.color;
            c.a = ending && Mathf.Sin(Time.time * statusIconBlinkSpeed) < 0f ? 0.2f : 1f;
            sr.color = c;
        }
    }
}
