using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>PROMPT_58: the player at a junction. Inside it the traffic keeps off the ways that cross the one he is on; waiting at the line of a junction without lights he gets his turn like every other car.</summary>
    public sealed partial class TrafficManager
    {
        const float PlayerLook = 0.2f, PlayerTurnAfter = 2f, PlayerTurnSeconds = 8f, PlayerStandsInside = 3f, PlayerAtLine = 9f, BesideReach = 16f;
        List<int>[] _waysOf, _roadsInto; readonly List<int> _playerWays = new List<int>(8); int _playerJunction = -1, _playerRoad = -1; float _playerLookIn, _playerStood;

        /// <summary>The junction that is held free for the player, or -1 (diagnostics and tests).</summary>
        public int PlayerJunction => _playerWays.Count > 0 ? _playerJunction : -1;

        void WatchPlayer(float dt)
        {
            if (_playerBody == null) { _playerWays.Clear(); return; }
            Vector3 v = _playerBody.linearVelocity; float speed2 = v.x * v.x + v.z * v.z; _playerStood = speed2 < 0.5f ? _playerStood + dt : 0f;
            if ((_playerLookIn -= dt) > 0f) return; _playerLookIn = PlayerLook;
            Vector3 p = _playerBody.position, f = _playerBody.transform.forward; FindPlayerWays(new Vector2(p.x, p.z), p.y, new Vector2(f.x, f.z).normalized, _playerStood);
        }

        /// <summary>Which ways are the player's now: `stood` = seconds he has been standing.</summary>
        public void FindPlayerWays(Vector2 at, float height, Vector2 heading, float stood)
        {
            if (_waysOf == null)
            {
                _waysOf = new List<int>[graph.junctions.Length]; _roadsInto = new List<int>[graph.junctions.Length]; for (int i = 0; i < _waysOf.Length; i++) { _waysOf[i] = new List<int>(); _roadsInto[i] = new List<int>(); }
                foreach (var l in graph.lanes) if (l.junction >= 0) (l.isConnector ? _waysOf : _roadsInto)[l.junction].Add(l.id);
            }
            _playerWays.Clear(); _playerRoad = -1; int j = -1; float best = 45f * 45f;
            for (int i = 0; i < graph.junctions.Length; i++) { if (graph.junctions[i].degree < 3) continue; float d = (graph.junctions[i].position - at).sqrMagnitude; if (d < best) { best = d; j = i; } }
            _playerJunction = j; if (j < 0) return;
            if (stood < PlayerStandsInside)
                foreach (int id in _waysOf[j])
                {
                    var way = graph.lanes[id]; for (float s = 1f; s < way.Length; s += 1.5f) if ((way.PointAt(s) - at).sqrMagnitude < 4f && Vector2.Dot(way.DirectionAt(s), heading) > 0.75f && Mathf.Abs(way.HeightAt(s) - height) < 3f) { _playerWays.Add(id); break; }
                }
            if (_playerWays.Count > 0) return; bool turn = !graph.junctions[j].signalised && stood >= PlayerTurnAfter && stood <= PlayerTurnAfter + PlayerTurnSeconds;
            foreach (int id in _roadsInto[j])
            {
                var road = graph.lanes[id]; Vector2 dir = road.DirectionAt(road.Length), d = road.PointAt(road.Length) - at; float ahead = Vector2.Dot(d, dir);
                if (ahead < -2f || ahead > BesideReach || Mathf.Abs(d.x * dir.y - d.y * dir.x) > 1.8f || Vector2.Dot(dir, heading) < 0.75f || Mathf.Abs(road.HeightAt(road.Length) - height) > 3f) continue; if (stood < PlayerTurnAfter + PlayerTurnSeconds) _playerRoad = id; if (turn && ahead <= PlayerAtLine) _playerWays.AddRange(road.next); return;
            }
        }

        /// <summary>Would this way through the junction cross the player's?</summary>
        public bool PlayerHolds(int junction, int way)
        {
            if (junction != _playerJunction) return false;
            // the navigation turns left from the outer lane: a car on the inner lane beside him lets him go first
            if (_playerRoad >= 0 && _beside != null && _beside[_playerRoad] >= 0 && graph.lanes[way].from == _beside[_playerRoad]) foreach (int id in graph.lanes[_playerRoad].next) if (graph.Conflicts(way, id)) return true;
            for (int i = 0; i < _playerWays.Count; i++) if (graph.Conflicts(way, _playerWays[i])) return true; return false;
        }
    }
}
