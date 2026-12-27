using System;
using System.Collections.Generic;
using RealDrive.Core;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>PROMPT_58: where people appear and as what: alone, two or three walking together, two or three talking, waiting at a bus stop, looking at a shop or a place, waiting at a zebra. Most of them ahead of the player.</summary>
    public sealed partial class CrowdManager
    {
        enum Kind : byte { Single, Walkers, Talkers, Stop, Crossing }
        struct Place { public Vector2 p; public int chain; public float s; public int id; public bool a; }

        [SerializeField] PedestrianCrossings crossings;
        public void SetCrossings(PedestrianCrossings c) { crossings = c; }
        public PedestrianCrossings Crossings => crossings;

        readonly int[] _ringChain = new int[2048]; readonly float[] _ringS = new float[2048]; int _ringCount; Vector2 _ringAt = new Vector2(1e9f, 1e9f), _lastPlayer;
        readonly List<CrowdPerson> _behind = new List<CrowdPerson>(CrowdRules.PoolSize); readonly List<int> _nearStops = new List<int>(), _nearCrossings = new List<int>(); Vector2[] _stopAt = Array.Empty<Vector2>();
        float _clock, _nextRecycle; int _frames, _party = 1; bool _fill = true; Vector2 _heading = Vector2.up;

        /// <summary>Test / count hook: somebody appeared or was taken away (distance to the camera, in the picture, first fill).</summary>
        public Action<CrowdPerson, float, bool, bool> Appeared, Vanished;

        void PreparePlaces()
        {
            _stopAt = new Vector2[paths.PoiCount]; for (int i = 0; i < _stopAt.Length; i++) { paths.PointAt(paths.poiChain[i], paths.poiS[i], out var p, out _, out _); _stopAt[i] = p; }
            _world.crossings = crossings; if (crossings == null) return; _world.endsOf = new List<(int, bool, float)>[paths.ChainCount];
            for (int i = 0; i < crossings.crossings.Length; i++) { var c = crossings.crossings[i]; Add(c.chainA, i, true, c.sA); Add(c.chainB, i, false, c.sB); }
            void Add(int chain, int crossing, bool a, float s) { (_world.endsOf[chain] ?? (_world.endsOf[chain] = new List<(int, bool, float)>())).Add((crossing, a, s)); }
        }

        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

        void RefreshRing(Vector2 player)
        {
            if ((player - _ringAt).sqrMagnitude < 36f) return; _ringAt = player; _ringCount = paths.CollectRing(player, CrowdRules.RingMin, CrowdRules.RingMax, _ringChain, _ringS);
            _nearStops.Clear(); _nearCrossings.Clear(); const float Far = CrowdRules.RingMax * CrowdRules.RingMax;
            for (int i = 0; i < _stopAt.Length; i++) if ((_stopAt[i] - player).sqrMagnitude < Far) _nearStops.Add(i);
            if (crossings != null) for (int i = 0; i < crossings.crossings.Length; i++) if ((Flat(crossings.crossings[i].a) - player).sqrMagnitude < Far) _nearCrossings.Add(i);
        }

        bool InPicture(Vector2 p, Vector2 camPos, Vector2 camForward) => CrowdRules.InViewWithin(p, camPos, camForward, HalfFovDeg, CrowdRules.DrawDistance + 5f);

        void Pass(Vector2 player, Vector2 camPos, Vector2 camForward)
        {
            if ((player - _lastPlayer).sqrMagnitude > 100f * 100f) _fill = true; _lastPlayer = player;      // the player was put somewhere else
            _heading = _world.carForward.sqrMagnitude > 0.01f ? _world.carForward.normalized : camForward.normalized;
            _dense = CrowdRules.DenseAround(player); int unhurried = CrowdRules.TargetCount(density, _dense, _hours, _dark); _target = Mathf.RoundToInt(unhurried * CityLevel.Share);
            if (density <= 0f) { while (_activeCount > 0) Remove(_activeCount - 1, camPos, camForward); return; }

            int ahead = 0, spare = -1; float spareKey = 0f; _behind.Clear();
            for (int i = _activeCount - 1; i >= 0; i--)
            {
                var p = _active[i]; float d = Vector2.Distance(p.Position2, player); bool seen = InPicture(p.Position2, camPos, camForward);
                if (d > CrowdRules.DespawnRadius || (p.Leaving && (p.Shown <= 0f || !seen))) { Remove(i, camPos, camForward); if (spare == _activeCount) spare = i; continue; }
                bool front = Vector2.Dot(p.Position2 - player, _heading) > 0f; if (front) ahead++;
                if (_target == 0) p.Leaving = true;                                             // the darkest hours, or no city here: everybody goes home
                if (!seen && !p.OnRoad) { float key = d * (front ? 1f : 2.5f); if (d > 25f && !front) _behind.Add(p); if (d > 25f && key > spareKey) { spareKey = key; spare = i; } }
            }
            bool turned = _activeCount >= _target && ahead < CrowdRules.AheadShare * _target - 1.5f && _clock >= _nextRecycle;      // enough people, but behind the player
            if (_activeCount > _target || turned)
            {
                _nextRecycle = _clock + 0.25f; int lacking = Mathf.CeilToInt(CrowdRules.AheadShare * _target) - ahead;
                if (turned && _behind.Count > 0) { for (int n = 0; n < Mathf.Min(3, lacking) && _behind.Count > 0; n++) { int far = 0; for (int k = 1; k < _behind.Count; k++) if ((_behind[k].Position2 - player).sqrMagnitude > (_behind[far].Position2 - player).sqrMagnitude) far = k; int at = Array.IndexOf(_active, _behind[far], 0, _activeCount); _behind.RemoveAt(far); if (at >= 0) Remove(at, camPos, camForward); } }
                else if (spare >= 0) Remove(spare, camPos, camForward);
                else if (_activeCount > unhurried) for (int i = 0; i < _activeCount; i++) if (!_active[i].Leaving && !_active[i].OnRoad && Vector2.Distance(_active[i].Position2, camPos) > CrowdRules.NoSpawnViewRange) { _active[i].Leaving = true; break; }
                if (!turned) return;
            }
            RefreshRing(player); if (_ringCount == 0) { _fill = false; return; }
            for (int tries = _fill ? 60 : 3; tries > 0 && _activeCount < _target; tries--) { int before = _activeCount; Party(player, camPos, camForward, ahead < CrowdRules.AheadShare * Mathf.Max(1, _activeCount)); for (int i = before; i < _activeCount; i++) if (Vector2.Dot(_active[i].Position2 - player, _heading) > 0f) ahead++; }
            _fill = false;
        }

        void Remove(int i, Vector2 camPos, Vector2 camForward)
        {
            var p = _active[i]; Vanished?.Invoke(p, Vector2.Distance(p.Position2, camPos), p.Shown > 0f && p.Lod < 2 && InPicture(p.Position2, camPos, camForward), false); Despawn(i);
        }

        /// <summary>One party (one to three people) at the best of some places of the ring.</summary>
        void Party(Vector2 player, Vector2 camPos, Vector2 camForward, bool wantAhead)
        {
            double roll = _rng.NextDouble(); var kind = roll < 0.24 && _nearStops.Count > 0 ? Kind.Stop : roll < 0.42 && _nearCrossings.Count > 0 && _world.traffic != null ? Kind.Crossing : roll < 0.56 ? Kind.Talkers : roll < 0.78 ? Kind.Walkers : Kind.Single;
            if (!Choose(kind, wantAhead, player, camPos, camForward, out var at) && (kind == Kind.Single || !Choose(kind = Kind.Single, wantAhead, player, camPos, camForward, out at))) return;
            int room = Mathf.Min(_target - _activeCount, CrowdRules.MaxActive - _activeCount), n = Mathf.Min(room, kind == Kind.Single ? 1 : kind == Kind.Walkers || kind == Kind.Talkers ? 2 + (_rng.NextDouble() < 0.35 ? 1 : 0) : 1 + _rng.Next(3)); if (n < 1) return;
            if (n == 1 && (kind == Kind.Walkers || kind == Kind.Talkers)) kind = Kind.Single;
            int party = ++_party, dir = _rng.Next(2) == 0 ? 1 : -1; float len = paths.ChainLength(at.chain); paths.PointAt(at.chain, at.s, out var centre, out var tangent, out var outward); float u = (float)_rng.NextDouble(), pace = 0f; float stay = 25f + 60f * (float)_rng.NextDouble();
            if (kind == Kind.Walkers && (dir > 0 ? len - at.s : at.s) < 12f) dir = -dir;
            for (int i = 0; i < n; i++)
            {
                float s = at.s, lat = 0f; Vector2 face = default; bool stands = false;
                switch (kind)
                {
                    case Kind.Walkers: s -= dir * (i == 2 ? 1.1f : 0.12f * i); lat = i == 0 ? -0.36f : i == 1 ? 0.36f : 0.05f; break;
                    case Kind.Talkers: { float r = n == 2 ? 0.48f : 0.6f, turn = i * 2f * Mathf.PI / n + u; s += Mathf.Cos(turn) * r; lat = 0.1f + Mathf.Sin(turn) * r * 0.8f; face = centre + outward * 0.1f; stands = true; break; }
                    case Kind.Stop:
                    {
                        bool bus = paths.poiKind[at.id] == (byte)CrowdPoiKind.BusStop; s += (i - (n - 1) * 0.5f) * (0.95f + 0.3f * u); lat = bus ? 0.25f + 0.2f * (float)_rng.NextDouble() : 0.35f; stands = true; face = bus ? centre - outward * 8f + tangent * ((float)_rng.NextDouble() * 6f - 3f) : paths.poiFace[at.id]; stay += bus ? 40f : 0f; break;
                    }
                }
                s = Mathf.Clamp(s, 0.2f, Mathf.Max(0.2f, len - 0.2f)); var person = PickModel(centre); if (person == null) return;
                float speed = CrowdRules.WalkSpeedFor(kind == Kind.Walkers ? 0.4f : (float)_rng.NextDouble(), person.ClipSpeed); if (kind == Kind.Walkers) { if (i == 0) pace = Mathf.Clamp(speed, 1.15f, 1.3f); speed = pace; }
                int poi = -1; float poiS = -1f; bool visitor = kind == Kind.Single && _rng.NextDouble() < CrowdRules.VisitorShare * 2f; if (visitor) FindPoi(at.chain, s, dir, out poi, out poiS);
                person.Activate(paths, at.chain, s, dir, speed, kind == Kind.Walkers ? Mathf.Repeat(u + i * 0.37f, 1f) : (float)_rng.NextDouble(), visitor && poi >= 0, poi, poiS, 0f, 0f); person.Party = party;
                if (kind == Kind.Walkers || stands) person.SetSide(lat); if (stands) { person.PlaceNow(paths); person.Stand(face, stay + 3f * i); }
                if (kind == Kind.Crossing) person.BeginCross(_world, at.id, at.a, (i - (n - 1) * 0.5f) * 0.75f, true);
                float d = Vector2.Distance(person.Position2, camPos); bool seen = InPicture(person.Position2, camPos, camForward); if (seen && !_fill) person.StartHidden();
                _active[_activeCount++] = person; Appeared?.Invoke(person, d, seen, _fill);
            }
        }

        bool Choose(Kind kind, bool wantAhead, Vector2 player, Vector2 camPos, Vector2 camForward, out Place best)
        {
            best = default; float bestScore = 0f;
            for (int k = 0; k < 14; k++)
            {
                Place at = default;
                if (kind == Kind.Stop) { at.id = _nearStops[_rng.Next(_nearStops.Count)]; at.chain = paths.poiChain[at.id]; at.s = paths.poiS[at.id]; at.p = _stopAt[at.id]; }
                else if (kind == Kind.Crossing) { at.id = _nearCrossings[_rng.Next(_nearCrossings.Count)]; at.a = _rng.Next(2) == 0; var c = crossings.crossings[at.id]; at.chain = at.a ? c.chainA : c.chainB; at.s = at.a ? c.sA : c.sB; at.p = Flat(at.a ? c.a : c.b); }
                else { int i = _rng.Next(_ringCount); at.chain = _ringChain[i]; at.s = _ringS[i]; paths.PointAt(at.chain, at.s, out at.p, out _, out _); }
                if (_fill ? !Reachable(at.p) : !CrowdRules.IsValidSpawn(at.p, _world.zones) || CrowdRules.InViewWithin(at.p, camPos, camForward, HalfFovDeg, CrowdRules.NoSpawnViewRange + 2.5f)) continue;      // (a party is up to 2 m wide)
                Vector2 rel = at.p - player; float side = Vector2.Dot(rel.normalized, _heading), score = (float)_rng.NextDouble() * (side > 0.7f ? wantAhead ? 6f : 1.5f : side > 0f ? wantAhead ? 2.5f : 1.2f : wantAhead ? 0.3f : 1f) * CrowdRules.DistrictFactor(DistrictMap.Of(at.p)); if (score <= bestScore) continue;
                bool crowded = false; for (int i = 0; i < _activeCount; i++) if (Vector2.Distance(_active[i].Position2, at.p) < CrowdRules.MinPersonGap) { crowded = true; break; }
                if (crowded) continue; best = at; bestScore = score;
            }
            return bestScore > 0f;
        }

        /// <summary>First fill (the picture is still black): in view is allowed.</summary>
        bool Reachable(Vector2 p) { float d = Vector2.Distance(p, _world.zones.player); return d >= CrowdRules.RingMin && d <= CrowdRules.RingMax && !CrowdRules.InClearZone(p, _world.zones); }

        void FindPoi(int chain, float s, int dir, out int poi, out float poiS)
        {
            poi = -1; poiS = -1f; var list = paths.PoisOfChain(chain); if (list.Length == 0) return; float len = paths.ChainLength(chain), bestAhead = 120f; bool closed = paths.chainClosed[chain];
            foreach (int i in list) { float ahead = (paths.poiS[i] - s) * dir; if (closed) ahead = Mathf.Repeat(ahead, len); if (ahead < 4f || ahead > bestAhead) continue; bestAhead = ahead; poi = i; poiS = paths.poiS[i]; }
        }

        /// <summary>Nobody walks through somebody else: who meets a person of another party on the same footpath steps to the free side for a moment.</summary>
        void KeepApart()
        {
            int frame = ++_frames;
            for (int i = 0; i < _activeCount; i++)
            {
                if ((frame + i) % 6 != 0) continue; var p = _active[i]; if (p.State != CrowdPerson.Mode.Walk || p.Dodging) continue;
                for (int k = 0; k < _activeCount; k++)
                {
                    var q = _active[k]; if (k == i || q.Chain != p.Chain || q.Party == p.Party || q.State == CrowdPerson.Mode.Cross) continue; float ds = (q.Distance - p.Distance) * p.Direction; if (ds < 0.2f || ds > 3f || Mathf.Abs(q.Lateral - p.Lateral) > 0.55f) continue;
                    if (q.State == CrowdPerson.Mode.Walk && q.Direction == p.Direction && q.WalkSpeed >= p.WalkSpeed) continue; p.Dodge(q.Lateral > 0.08f ? -0.5f : 0.65f, 2.2f); break;
                }
            }
        }
    }
}
