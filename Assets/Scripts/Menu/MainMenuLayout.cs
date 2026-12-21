// MainMenuLayout.cs
// Tipe data UI yang dipakai MainMenuUI (selector opsi, baris pemain, susunan detail).
// Semua [Serializable] biasa (bukan komponen), jadi nilai yang tersimpan di scene tetap terbaca.

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    [Serializable]
    public class OptionSelector
    {
        public Button prev;
        public Button next;
        [Tooltip("Teks nilai terpilih.")] public TMP_Text label;

        private List<string> _names = new List<string>();
        private Action<int> _changed;
        private int _index;
        private bool _wired;

        public int Index => _index;

        public void Setup(List<string> names, int index, Action<int> changed)
        {
            _names = names ?? new List<string>();
            _changed = changed;
            if (!_wired)
            {
                _wired = true;
                if (prev != null) prev.onClick.AddListener(() => Step(-1));
                if (next != null) next.onClick.AddListener(() => Step(1));
            }
            Set(index, false);
            SetLocked(changed == null);
        }

        private void Step(int d)
        {
            if (_names.Count == 0 || _changed == null) return;
            Set((_index + d + _names.Count) % _names.Count, true);
        }

        public void Set(int index, bool notify)
        {
            if (_names.Count == 0) { Refresh(); return; }
            _index = Mathf.Clamp(index, 0, _names.Count - 1);
            Refresh();
            if (notify) _changed?.Invoke(_index);
        }

        private void Refresh()
        {
            if (label != null) label.text = _index >= 0 && _index < _names.Count ? _names[_index] : "";
        }

        /// <summary>Terkunci: tombol prev/next disembunyikan (hanya teks nilai yang tampil).</summary>
        public void SetLocked(bool locked)
        {
            if (prev != null) prev.gameObject.SetActive(!locked);
            if (next != null) next.gameObject.SetActive(!locked);
        }
    }

    /// <summary>Satu baris pemain: nama (input), tipe (human / bot / hapus), faksi, warna, regu. Tiga tombol terakhir berganti pilihan tiap ditekan.</summary>
    [Serializable]
    public class PlayerSlotUI
    {
        public GameObject root;
        [Tooltip("Opsional: nomor pemain.")] public TMP_Text numberText;
        public TMP_InputField nameInput;
        [Tooltip("Tekan = Human -> Bot AI -> Hapus pemain -> Human.")] public Button typeButton;
        public Image typeIcon;
        [Tooltip("Tekan = ganti faksi (termasuk Random). Hover = nama faksi.")] public Button factionButton;
        public Image factionIcon;
        [Tooltip("Tekan = ganti warna (unik antar pemain).")] public Button colorButton;
        public Image colorImage;
        [Tooltip("Tekan = ganti regu.")] public Button teamButton;
        public TMP_Text teamText;
        [NonSerialized] public bool wired;
    }

    /// <summary>Susunan detail di kanan. skirmishLayout: halaman pemain + halaman opsi. scenarioLayout / savedLayout: 1 halaman.</summary>
    [Serializable]
    public class DetailLayout
    {
        public GameObject root;
        [Tooltip("Halaman daftar pemain (kosong = selalu tampil).")] public GameObject playersPage;
        [Tooltip("Halaman opsi game (kosong = tidak ada halaman terpisah).")] public GameObject optionsPage;
        [Tooltip("Di halaman pemain: pindah ke halaman opsi.")] public Button showOptionsButton;
        [Tooltip("Di halaman opsi: kembali ke halaman pemain.")] public Button showPlayersButton;
        public Button resetPlayersButton;
        public Button resetOptionsButton;
        [Tooltip("Mulai (peta baru) / Muat (saved game) - tombol milik layout ini.")] public Button startButton;
        [Tooltip("Hanya di layout saved games.")] public Button deleteButton;
        public PlayerSlotUI[] slots = new PlayerSlotUI[4];
        public OptionSelector fog;
        public OptionSelector tech;
        public OptionSelector unitCap;
        public OptionSelector startingUnits;
        public OptionSelector gameMode;
        [Tooltip("Skirmish: jumlah pemain, dari 2 sampai batas maksimal peta.")] public OptionSelector playerCount;
        [Tooltip("Skirmish: Same as preset / Random (spawn point acak).")] public OptionSelector spawn;
        [NonSerialized] public bool wired;
    }
}
