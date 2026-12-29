using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.Economy;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.App
{
    /// <summary>Прогресс в памяти игры: у игрока переживает перезапуск, у прогона — нет.</summary>
    public sealed class GamePrefsStore : IKeyValueStore
    {
        public int GetInt(string key, int fallback) => GamePrefs.GetInt(key, fallback);
        public void SetInt(string key, int value) => GamePrefs.SetInt(key, value);
        public void Save() => GamePrefs.Save();
    }

    /// <summary>
    /// Координаты точек заказов (имена — <see cref="OrderTable.Spots"/>). Точки в рядах — середины проходов между столами
    /// (раскладка ChorsuGreyboxBuilder.BuildStallBlock: ряды по 2.5 м, проход 4 м), прижатые к NavMesh, чтобы до них точно
    /// можно было дойти. Если раскладка рядов поменяется — поправить здесь.
    /// </summary>
    public static class OrderSpots
    {
        static readonly Dictionary<string, Vector3> Nominal = new()
        {
            // Саид-ака — в куполе, в проходе между средним и внешним кольцом прилавков (плейтест 15.12: «первое задание
            // веди внутрь купола»); северный вход r=36, кольца 21.5 и 29 (ChorsuGreyboxBuilder.BuildDome)
            [OrderTable.Spots.SaidStall] = new Vector3(4f, 0f, 25f),
            [OrderTable.Spots.FruitRows] = new Vector3(56f, 0.15f, 52f),    // проход между рядами 3 и 4, первый сегмент
            [OrderTable.Spots.DonkeyPost] = ChorsuRiding.DonkeyPos,
            [OrderTable.Spots.Textiles] = new Vector3(-56f, 0.15f, -3f),    // ряды тканей, проход у восточного пандуса
            [OrderTable.Spots.Bread] = new Vector3(60f, 0.15f, 0.5f),
            [OrderTable.Spots.Dishes] = new Vector3(55f, 0.15f, -56f),
            [OrderTable.Spots.Wholesale] = new Vector3(-58f, 0f, 66f),
            [OrderTable.Spots.Kukeldash] = new Vector3(0f, 0f, -93f),
            [OrderTable.Spots.VanStreet] = ChorsuRiding.VanPos,
            [OrderTable.Spots.Crafts] = new Vector3(90.5f, 0f, -4.5f),      // перед навесами мастеров (ChorsuPlacesBuilder)
            [OrderTable.Spots.Bakery] = new Vector3(62f, 0f, -30.6f),       // перед витринами нонвойхоны (ChorsuFoodBuilder)
            [OrderTable.Spots.FoodRow] = new Vector3(93f, 0f, -31.9f),      // между прилавками и столами
            [OrderTable.Spots.Domes] = new Vector3(-72f, 0f, -34.2f),
            [OrderTable.Spots.Mahalla] = new Vector3(-41f, 0f, 97.5f),      // перед мостиком к воротам двора
        };

        static readonly Dictionary<string, Vector3> Cache = new();
        /// <summary>Место, которое знает только сцена (своя лавка).</summary>
        public static void Set(string spot, Vector3 p) { if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) p = hit.position; Cache[spot] = p; }

        /// <summary>Точка в мире. Metro — старт игрока (его передаёт ChorsuOrders), остальное — из таблицы + NavMesh.</summary>
        public static Vector3 Get(string spot, Vector3 metro)
        {
            if (spot == OrderTable.Spots.Metro) return metro;
            if (spot == OrderTable.Spots.VanStreet && ChorsuRiding.Current && ChorsuRiding.Current.Van) return ChorsuRiding.Current.VanSpot;
            if (Cache.TryGetValue(spot, out var c)) return c;
            var p = Nominal.TryGetValue(spot, out var n) ? n : metro;
            if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) p = hit.position;
            Cache[spot] = p;
            return p;
        }

        /// <summary>Длина пути по NavMesh (для оплаты), иначе прямая × 1.3.</summary>
        public static float PathLength(Vector3 a, Vector3 b, bool streetsOnly)
        {
            float straight = Vector3.Distance(Flat(a), Flat(b));
            if (streetsOnly) return straight * 1.3f;
            var path = new NavMeshPath();
            if (NavMesh.SamplePosition(a, out var ha, 3f, NavMesh.AllAreas) && NavMesh.SamplePosition(b, out var hb, 3f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                float len = 0f;
                for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                return Mathf.Max(len, straight);
            }
            return straight * 1.3f;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
