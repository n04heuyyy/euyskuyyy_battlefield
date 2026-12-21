// GridMapLoader.Spawning.cs
// Bagian dari GridMapLoader (partial): unit & building (GameObject).

using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Tilemaps;
using MapTools;

namespace Game.Map
{
    public partial class GridMapLoader
    {
        // --------------------------------------------------------------
        // Unit & Building (GameObject)
        // --------------------------------------------------------------

        private Dictionary<string, UnitView> SpawnUnits(GameMapData data)
        {
            var spawned = new Dictionary<string, UnitView>();
            if (data.units == null || unitPrefab == null) return spawned;

            foreach (UnitPlacement placement in data.units)
            {
                UnitDefinition def = database != null ? database.GetUnit(placement.type) : null;
                if (def == null)
                {
                    string knownIds = database != null ? database.DescribeKnownUnitIds() : "(database kosong)";
                    Debug.LogWarning($"[GridMapLoader] UnitDefinition dengan id \"{placement.type}\" tidak ditemukan (unit \"{placement.id}\"). Id yang terdaftar di database: {knownIds}");
                    continue;
                }

                Vector3 worldPos = GetWorldPosition(placement.x, placement.y, data.mapHeight);
                GameObject instance = Instantiate(unitPrefab, worldPos, Quaternion.identity, unitsParent);
                instance.name = $"Unit_{placement.id}_{placement.type}";

                UnitView view = instance.GetComponent<UnitView>();
                if (view == null)
                {
                    Debug.LogError("[GridMapLoader] unitPrefab tidak punya komponen UnitView.");
                    Destroy(instance);
                    continue;
                }
                if (string.IsNullOrEmpty(placement.id) || spawned.ContainsKey(placement.id)) // id ganda (mis. banyak bangkai "tw") dibuat unik supaya save/garnisun tidak bentrok
                {
                    string baseId = string.IsNullOrEmpty(placement.id) ? "unit" : placement.id; int n = 2;
                    while (spawned.ContainsKey(baseId + "_" + n)) n++;
                    placement.id = baseId + "_" + n;
                }
                def = StartingTechPlan.Upgrade(placement.owner, def); // upgrade teknologi awal skirmish diterapkan langsung saat lahir
                def = ScenarioOverrides.Apply(def, placement.overrides); // nama/stat khusus unit ini dari JSON (opsional)
                view.Initialize(placement, def);
                view.cellWorldSize = grid != null ? grid.cellSize.x : data.cellSize;
                ApplyVisualScale(instance, unitVisualScale, autoFitUnitsToCell);

                _spawnedUnits.Add(instance);
                spawned[placement.id] = view;
                _unitsByCell[new Vector2Int(placement.x, placement.y)] = view;
            }
            {
                int neutral = 0, neutralSpawned = 0;
                foreach (UnitPlacement up in data.units) if (up != null && up.owner < 0) { neutral++; if (spawned.ContainsKey(up.id ?? "")) neutralSpawned++; }
                GameLog.Info($"[GridMapLoader] Unit dimuat: {spawned.Count}/{data.units.Count} (netral: {neutralSpawned}/{neutral}), sumber peta: {(GameSession.LastMapJson != null ? "dari menu/session" : "langsung")}.");
            }
            return spawned;
        }

        private void SpawnBuildings(GameMapData data, Dictionary<string, UnitView> spawnedUnitsById)
        {
            if (data.buildings == null || buildingPrefab == null) return;

            foreach (BuildingPlacement placement in data.buildings)
            {
                BuildingDefinition def = database != null ? database.GetBuilding(placement.type) : null;
                if (def == null)
                {
                    Debug.LogWarning($"[GridMapLoader] BuildingDefinition dengan id \"{placement.type}\" tidak ditemukan (building \"{placement.id}\").");
                    continue;
                }

                Vector3 worldPos = GetWorldPosition(placement.x, placement.y, data.mapHeight);
                GameObject instance = Instantiate(buildingPrefab, worldPos, Quaternion.identity, buildingsParent);
                instance.name = $"Building_{placement.id}_{placement.type}";

                BuildingView view = instance.GetComponent<BuildingView>();
                if (view == null)
                {
                    Debug.LogError("[GridMapLoader] buildingPrefab tidak punya komponen BuildingView.");
                    Destroy(instance);
                    continue;
                }
                def = ScenarioOverrides.Apply(def, placement.overrides); // nama/stat khusus bangunan ini dari JSON (opsional)
                view.Initialize(placement, def);
                ApplyBuildingVisual(instance, view, def);
                _spawnedBuildings.Add(instance);
                _buildingsByCell[new Vector2Int(placement.x, placement.y)] = view;

                // Unit yang tercatat sebagai garnisun disembunyikan dari layer utama; nantinya
                // ditampilkan lewat layer ke-4 (unit di dalam building saat dipilih) - menyusul.
                if (view.garrisonedUnitIds != null)
                {
                    foreach (string garrisonedId in view.garrisonedUnitIds)
                    {
                        if (spawnedUnitsById != null && spawnedUnitsById.TryGetValue(garrisonedId, out UnitView unitView))
                        {
                            // Pindahkan dari registry sel ke isi building (urutan = urutan di JSON).
                            RemoveUnit(unitView, new Vector2Int(unitView.gridX, unitView.gridY));
                            GarrisonContainer.GetOrCreate(instance).AddInitial(unitView);
                        }
                    }
                }
            }
        }
    }
}
