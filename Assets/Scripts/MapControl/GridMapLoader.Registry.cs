// GridMapLoader.Registry.cs
// Bagian dari GridMapLoader (partial): registry posisi & konversi klik.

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
        // Registry posisi & konversi klik (dipakai UnitInteractionController, CombatExecutor)
        // --------------------------------------------------------------

        public UnitView GetUnitAt(Vector2Int dataCell)
        {
            _unitsByCell.TryGetValue(dataCell, out UnitView view);
            return view != null && view.gameObject.activeSelf ? view : null;
        }

        public BuildingView GetBuildingAt(Vector2Int dataCell)
        {
            _buildingsByCell.TryGetValue(dataCell, out BuildingView view);
            return view;
        }

        /// <summary>Semua unit yang pernah displawn (termasuk yang sedang tersembunyi karena di dalam building), tidak bergantung posisi. Dipakai TurnManager untuk reset state per giliran.</summary>
        public IEnumerable<UnitView> GetAllUnits()
        {
            foreach (GameObject go in _spawnedUnits)
            {
                if (go == null) continue;
                UnitView view = go.GetComponent<UnitView>();
                if (view != null) yield return view;
            }
        }

        /// <summary>Semua building yang pernah displawn (dipakai penghitung batas building/TC).</summary>
        public IEnumerable<BuildingView> GetAllBuildings()
        {
            foreach (GameObject go in _spawnedBuildings)
            {
                if (go == null) continue;
                BuildingView view = go.GetComponent<BuildingView>();
                if (view != null) yield return view;
            }
        }

        /// <summary>Panggil setelah unit selesai berpindah sel, supaya registry tetap akurat.</summary>
        public void SetUnitCell(UnitView view, Vector2Int oldCell, Vector2Int newCell)
        {
            if (_unitsByCell.TryGetValue(oldCell, out UnitView occupant) && occupant == view)
            {
                _unitsByCell.Remove(oldCell);
            }
            _unitsByCell[newCell] = view;
        }

        /// <summary>Panggil saat unit mati/dihapus dari map, supaya tidak jadi hantu di registry.</summary>
        public void RemoveUnit(UnitView view, Vector2Int cell)
        {
            if (_unitsByCell.TryGetValue(cell, out UnitView occupant) && occupant == view)
            {
                _unitsByCell.Remove(cell);
            }
        }

        /// <summary>Panggil saat building hancur, supaya tidak jadi hantu di registry.</summary>
        public void RemoveBuilding(BuildingView view, Vector2Int cell)
        {
            if (_buildingsByCell.TryGetValue(cell, out BuildingView occupant) && occupant == view)
            {
                _buildingsByCell.Remove(cell);
            }
        }

        /// <summary>Konversi posisi world (misal dari klik mouse) ke koordinat data (x,y sesuai JSON). Null kalau di luar area map.</summary>
        public Vector2Int? WorldToDataCell(Vector3 worldPosition)
        {
            if (_currentMapData == null || grid == null) return null;

            Vector3Int cell = grid.WorldToCell(worldPosition);
            int dataX = cell.x;
            int dataY = _currentMapData.mapHeight - 1 - cell.y;
            if (dataX < 0 || dataX >= _currentMapData.mapWidth || dataY < 0 || dataY >= _currentMapData.mapHeight) return null;

            return new Vector2Int(dataX, dataY);
        }
    }
}
