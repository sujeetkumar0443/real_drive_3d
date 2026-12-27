using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>PROMPT_58: company for the player. Cars far away or on the street under the flyover do not make his own road look alive; when hardly anybody is near him, cars prefer the ways on which they come towards him.</summary>
    public sealed partial class TrafficManager
    {
        const float CompanyReach = 110f, OnMyRoad = 12f;
        int _myRoad = -1;                                 // the road segment the player is on, or -1
        int _myWay = int.MinValue;                        // the lane he is on and whether he drives along it
        readonly System.Collections.Generic.HashSet<int> _oncoming = new System.Collections.Generic.HashSet<int>();      // the lanes of that road that come towards him
        readonly System.Collections.Generic.HashSet<int> _toMyRoad = new System.Collections.Generic.HashSet<int>();      // lanes from which a car can turn onto it at their end

        /// <summary>Cars in the picture within 110 m at the player's own height.</summary>
        public int NearCars { get; private set; }
        /// <summary>Fewer than two of them by day (one at night).</summary>
        bool Lonely => _myRoad >= 0 && NearCars < (_darkness > 0.5f ? 1 : 2);

        static bool IsCompany(Vector3 car, Vector3 player, float distance) => distance < CompanyReach && Mathf.Abs(car.y - player.y) < 3f + distance * 0.06f;

        void FindMyRoad(Vector2 at, float height, Vector2 heading)
        {
            int near = -1; float best = OnMyRoad * OnMyRoad;
            for (int i = 0; i < _spots.Count; i++) { var s = _spots[i]; float d = (s.pos - at).sqrMagnitude; if (d < best && Mathf.Abs(s.y - height) < 3f) { best = d; near = i; } }
            if (near < 0) return;
            var mine = graph.lanes[_spots[near].lane]; bool along = Vector2.Dot(_spots[near].dir, heading) >= 0f; int way = along ? mine.id : -mine.id - 1;
            if (way == _myWay) return; _myWay = way; _myRoad = mine.segment; _oncoming.Clear(); _toMyRoad.Clear();
            Vector2 start = mine.PointAt(0f), end = mine.PointAt(mine.Length);
            foreach (var l in graph.lanes)
            {
                if (l.isConnector || l.segment != _myRoad) continue; Vector2 a = l.PointAt(0f);
                bool sameWay = (a - start).sqrMagnitude <= (a - end).sqrMagnitude; if (sameWay != along) _oncoming.Add(l.id);
            }
            foreach (var l in graph.lanes) if (l.isConnector && l.from >= 0 && l.next.Length > 0 && _oncoming.Contains(l.next[0])) _toMyRoad.Add(l.from);
        }

        /// <summary>How much a car (or a place for a new one) is wanted on this road lane. Only oncoming cars are called: cars going the player's way would queue in front of him and cost him time.</summary>
        float Company(Lane road) => !Lonely ? 1f : _oncoming.Contains(road.id) ? 6f : _toMyRoad.Contains(road.id) ? 3f : 1f;
    }
}
