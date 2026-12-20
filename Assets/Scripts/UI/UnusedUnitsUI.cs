// UnusedUnitsUI.cs
// Pemeriksa "unit belum digunakan" (dibuat otomatis, TIDAK perlu dipasang di Inspector).
// Daftar = milik pemain aktif yang:
//   - unit: belum bergerak giliran ini DAN punya tempat untuk dituju;
//   - bangunan penyerang: belum menyerang sekali pun giliran ini DAN ada target musuh yang terlihat;
//   - bangunan produksi (TC dll.) yang kotak produksinya kosong.
// Tombol (kiri/kanan atau hotkey Q / E) baru muncul setelah End Turn ditekan di giliran ini, dan hilang kalau daftarnya kosong.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public class UnusedUnitsUI : MonoBehaviour
    {
        public static bool EndTurnPressed;

        [Header("Tombol (dibuat di editor, taruh komponen ini di objek yang SELALU aktif, bukan di tombolnya)")]
        public Button prevButton;
        public Button nextButton;
        [Tooltip("Opsional: objek pembungkus kedua tombol. Kosong = tombol kiri & kanan ditampilkan / disembunyikan langsung.")]
        public GameObject container;
        public float refreshInterval = 0.4f;

        private TurnManager _tm;
        private UnitInteractionController _ui;
        private GridMapLoader _loader;
        private CameraController _cam;
        private ConfirmDialogUI _confirm;
        private bool _visible = true;
        private bool _wired;
        private int _lastOwner = -1;
        private float _next;
        private readonly List<Component> _items = new List<Component>();
        private int _index = -1;

        private void Awake() { EndTurnPressed = false; }

        private void Update()
        {
            if (!_wired)
            {
                _wired = true;
                if (prevButton != null) prevButton.onClick.AddListener(() => Step(-1));
                if (nextButton != null) nextButton.onClick.AddListener(() => Step(1));
                if (prevButton == null || nextButton == null) Debug.LogWarning("[UnusedUnitsUI] prevButton / nextButton belum diisi di Inspector.");
                SetVisible(false);
            }
            if (_tm == null) _tm = FindAnyObjectByType<TurnManager>();
            if (_ui == null) _ui = FindAnyObjectByType<UnitInteractionController>();
            if (_loader == null) _loader = GridMapLoader.Current;
            if (_tm == null || _ui == null || _loader == null) return;

            if (_tm.ActiveOwner != _lastOwner) { _lastOwner = _tm.ActiveOwner; EndTurnPressed = false; _items.Clear(); _index = -1; SetVisible(false); }

            if (Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + refreshInterval;
                Rebuild();
            }

            if (_visible && !BlockedByDialog())
            {
                Keyboard k = Keyboard.current;
                if (k != null)
                {
                    if (k.qKey.wasPressedThisFrame) Step(-1);
                    if (k.eKey.wasPressedThisFrame) Step(1);
                }
            }
        }

        private bool BlockedByDialog()
        {
            if (TurnHandoverUI.IsShowing) return true;
            if (_confirm == null) _confirm = FindAnyObjectByType<ConfirmDialogUI>();
            return _confirm != null && _confirm.IsOpen;
        }

        private void Rebuild()
        {
            if (!EndTurnPressed) { SetVisible(false); return; }
            int owner = _tm.ActiveOwner;
            var found = new List<Component>();
            foreach (UnitView u in _loader.GetAllUnits())
                if (u != null && u.owner == owner && u.currentHp > 0 && !HasWaypoint(u) && _ui.CanReallyMove(u)) found.Add(u);
            foreach (BuildingView b in _loader.GetAllBuildings())
            {
                if (b == null || b.owner != owner || b.currentHp <= 0 || b.IsUnderConstruction || b.Definition == null) continue;
                if (b.Definition.CanAttack && !b.IsMine && b.MaxActions > 0 && b.actionsRemaining >= b.MaxActions && b.HasVisibleAttackTarget) { found.Add(b); continue; }
            }
            foreach (BuildingView b in _tm.GetIdleBuildings(owner)) if (!found.Contains(b)) found.Add(b);

            _items.Clear(); _items.AddRange(found);
            if (_items.Count == 0) { SetVisible(false); _index = -1; return; }
            if (_index >= _items.Count) _index = -1;
            SetVisible(true);
        }

        private void Step(int dir)
        {
            if (_items.Count == 0) return;
            _index = _index < 0 ? (dir > 0 ? 0 : _items.Count - 1) : (_index + dir + _items.Count) % _items.Count;
            Component c = _items[_index];
            if (c is UnitView u) { _ui.SelectUnitFromUI(u); Focus(u.IsGarrisoned && u.Carrier != null ? u.Carrier.transform.position : u.transform.position); }
            else if (c is BuildingView b) { _ui.SelectBuildingFromUI(b); Focus(b.transform.position); }
        }

        private void Focus(Vector3 pos)
        {
            if (_cam == null) _cam = FindAnyObjectByType<CameraController>();
            if (_cam != null) _cam.FocusOnSmooth(pos);
        }

        // Unit yang sudah punya waypoint akan berjalan sendiri di akhir giliran: tidak dianggap "belum dipakai".
        private static bool HasWaypoint(UnitView u) => WaypointController.Current != null && WaypointController.Current.HasWaypoint(u);

        private void SetVisible(bool v)
        {
            _visible = v;
            if (container != null) { if (container.activeSelf != v) container.SetActive(v); }
            else
            {
                if (prevButton != null && prevButton.gameObject.activeSelf != v) prevButton.gameObject.SetActive(v);
                if (nextButton != null && nextButton.gameObject.activeSelf != v) nextButton.gameObject.SetActive(v);
            }
        }
    }
}