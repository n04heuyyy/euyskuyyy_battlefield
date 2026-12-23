// BotProfile.cs
// Letakkan di: Assets/Scripts/Bot/BotProfile.cs
//
// Semua angka perilaku bot dikumpulkan di sini supaya mudah disetel / dibuat profil lain (easy, hard, dst).
// Buat asset lewat menu Assets > Create > Game > Bot Profile, lalu isi ke BotController.profile.
// Kalau tidak ada asset, BotController memakai profil bawaan "balanced" (nilai default di bawah).

using UnityEngine;

namespace Game.Map
{
    [CreateAssetMenu(menuName = "Game/Bot Profile", fileName = "BotProfile_Balanced")]
    public class BotProfile : ScriptableObject
    {
        [Header("Kecepatan")]
        [Tooltip("Jeda (detik) antar aksi bot kalau ada pemain manusia yang menonton.")]
        public float actionDelay = 0.15f;
        [Tooltip("Jeda (detik) antar aksi kalau SEMUA pemain bot (mode uji bot vs bot).")]
        public float fastDelay = 0.02f;
        [Tooltip("Kamera mengikuti aksi bot (hanya kalau ada pemain manusia).")]
        public bool followCamera = true;
        [Tooltip("Batas waktu nyata satu giliran bot (detik). Lewat batas ini giliran dipaksa berakhir supaya permainan tidak macet.")]
        public float turnTimeout = 120f;

        [Header("Serangan")]
        [Tooltip("Skor minimum sebuah serangan supaya dilakukan.")]
        public float minAttackScore = 0.05f;
        [Tooltip("Bonus skor kalau serangan diperkirakan membunuh target (x nilai target).")]
        public float killBonus = 0.75f;
        [Tooltip("Bobot bonus damage senjata terhadap target (x nilai target).")]
        public float bonusDamageWeight = 0.5f;
        [Tooltip("Bobot risiko (balasan serangan & ancaman musuh di sel tujuan). Makin besar = makin hati-hati.")]
        public float riskWeight = 1f;
        [Tooltip("Agresi: > 1 mengurangi bobot risiko, < 1 menambahnya.")]
        [Range(0.3f, 2f)] public float aggression = 1f;

        [Header("Gerak")]
        [Tooltip("Unit yang sudah lebih dekat ke tujuan daripada median pasukan sebesar ini (sel) menunggu yang lain, selama belum ada musuh dekat.")]
        public int groupLeash = 4;
        [Tooltip("Jarak (sel) ke musuh terlihat terdekat di bawah ini = unit tidak menunggu pasukan.")]
        public int contactDistance = 8;
        [Tooltip("Jarak antar titik sampel penjelajahan (sel) saat musuh belum ditemukan.")]
        public int exploreStep = 5;

        [Header("Ekonomi")]
        [Tooltip("Jumlah riset yang boleh berjalan bersamaan (ditambah 1 per 4 pabrik).")]
        public int parallelResearch = 1;
        [Tooltip("Pengurang skor unit per unit sejenis yang sudah dimiliki (keragaman komposisi).")]
        public float duplicatePenalty = 0.15f;
        [Tooltip("Pengurang skor unit per unit sejenis yang sedang diproduksi di bangunan lain.")]
        public float queuedPenalty = 0.3f;
        [Tooltip("Pengali skor untuk unit yang bisa merebut bangunan saat jumlah perebut masih kurang.")]
        public float capturerBonus = 2f;

        [Header("Mundur (tahap 2, belum dipakai)")]
        [Range(0f, 1f)] public float retreatHpFraction = 0.35f;

        [Header("Debug")]
        [Tooltip("Tulis keputusan bot ke Console (hanya Editor / Development Build).")]
        public bool logDecisions = true;

        public static BotProfile CreateDefault()
        {
            BotProfile p = CreateInstance<BotProfile>();
            p.name = "BotProfile_Default";
            return p;
        }
    }
}