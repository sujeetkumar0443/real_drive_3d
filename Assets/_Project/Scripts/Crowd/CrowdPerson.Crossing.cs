using RealDrive.World;
using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>PROMPT_58: a person who uses a zebra crossing, stands somewhere for a while, walks in company, steps round others, and fades in and out.</summary>
    public sealed partial class CrowdPerson
    {
        enum Leg : byte { ToKerb, Waiting, OnStripes, ToPath, GiveUp }
        int _cross = -1, _counted = -1, _via; bool _fromA; Leg _leg; float _crossOff, _ask, _held, _y, _noCross; float _home = float.NaN; float _dodge, _pace = 1f; float _shown = 1f; uint _user = uint.MaxValue;
        ICrossingTraffic _traffic;

        /// <summary>People of one party share this number (they decide the same at a crossing).</summary>
        public int Party { get; set; }
        public int Crossing => State == Mode.Cross ? _cross : -1;
        public bool OnRoad => State == Mode.Cross && _leg == Leg.OnStripes;
        public bool WaitsAtKerb => State == Mode.Cross && _leg == Leg.Waiting;
        /// <summary>1 = solid, 0 = gone (dithered).</summary>
        public float Shown => _shown;
        /// <summary>Fades out; the manager takes the person away afterwards.</summary>
        public bool Leaving { get; set; }
        public void StartHidden() { _shown = 0f; }

        float Home => float.IsNaN(_home) ? LateralFor(_dir) : _home;
        /// <summary>A fixed place across the footpath (people who walk side by side).</summary>
        public void SetSide(float lateral, bool now = true) { _home = lateral; _latTarget = lateral; if (now) _lat = lateral; }

        /// <summary>Stands and looks at a point for some seconds, then walks on.</summary>
        public void Stand(Vector2 face, float seconds) { State = Mode.Stop; _timer = seconds; _face = face; _hasFace = true; _faceDir = (face - Position2).sqrMagnitude > 1e-4f ? (face - Position2).normalized : _faceDir; SetMoving(false); }

        /// <summary>Takes the place across the footpath at once.</summary>
        public void PlaceNow(CrowdPathData paths) { paths.PointAt(_chain, _s, out var p, out _, out var o); Position2 = p + o * _lat; }

        public void Dodge(float lateral, float seconds) { _dodge = seconds; _latTarget = lateral; }
        public bool Dodging => _dodge > 0f;

        void SetPace(float pace) { if (Mathf.Approximately(pace, _pace)) return; _pace = pace; if (animator != null) animator.speed = _speed * pace / ClipSpeed; }

        void ResetExtras()
        {
            LeaveStripes(); _cross = -1; _home = float.NaN; _dodge = 0f; _pace = 1f; _shown = 1f; _noCross = 0f; Leaving = false; Party = 0; _held = 0f;
        }

        void StepExtras(float dt)
        {
            _noCross -= dt; _shown = Mathf.MoveTowards(_shown, Leaving ? 0f : 1f, dt / CrowdRules.FadeSeconds);
            if (_dodge > 0f) { _dodge -= dt; if (_dodge <= 0f && State != Mode.Aside) _latTarget = Home; }
        }

        // ------------------------------------------------------------------ zebra crossings

        /// <summary>Goes to the zebra; `atKerb` = already stands there (spawned as somebody who waits).</summary>
        public void BeginCross(CrowdWorld w, int crossing, bool fromA, float offset, bool atKerb)
        {
            var c = w.crossings.crossings[crossing]; _cross = crossing; _fromA = fromA; _crossOff = offset; State = Mode.Cross; _leg = atKerb ? Leg.Waiting : Leg.ToKerb; _timer = 0f; _ask = 0f; _held = 0f; _traffic = w.traffic; _y = w.paths.HeightAt(_chain, _s);
            if (!atKerb) return; Ends(c, out var from, out var to); Position2 = from; _y = fromA ? c.a.y : c.b.y; _faceDir = (to - from).normalized; SetMoving(false); transform.SetPositionAndRotation(new Vector3(from.x, _y, from.y), Quaternion.LookRotation(new Vector3(_faceDir.x, 0f, _faceDir.y)));
        }

        void Ends(PedestrianCrossings.Crossing c, out Vector2 from, out Vector2 to)
        {
            Vector2 a = new Vector2(c.a.x, c.a.z), b = new Vector2(c.b.x, c.b.z), d = (b - a).normalized, side = new Vector2(d.y, -d.x) * _crossOff; a += side; b += side; from = _fromA ? a : b; to = _fromA ? b : a;
        }

        void LeaveStripes() { if (_counted >= 0 && _traffic != null) _traffic.AddPeople(_counted, -1); _counted = -1; }

        /// <summary>One step straight towards a point; true = there.</summary>
        bool GoTo(Vector2 to, float dt)
        {
            SetMoving(true); Vector2 d = to - Position2; float left = d.magnitude, step = _speed * _pace * GaitFactor() * dt; if (left <= Mathf.Max(step, 0.03f)) { Position2 = to; return true; }
            Position2 += d / left * step; Face(d / left, dt); return false;
        }
        void Face(Vector2 want, float dt) { _faceDir = Vector2.MoveTowards(_faceDir, want, 5f * dt); if (_faceDir.sqrMagnitude < 1e-4f) _faceDir = want; }

        void StepCross(float dt, CrowdWorld w)
        {
            var c = w.crossings.crossings[_cross]; Ends(c, out var from, out var to); float yFrom = _fromA ? c.a.y : c.b.y, yTo = _fromA ? c.b.y : c.a.y;
            switch (_leg)
            {
                case Leg.ToKerb:
                    _y = Mathf.MoveTowards(_y, yFrom, 0.4f * dt); if (GoTo(from, dt)) { _leg = Leg.Waiting; _timer = 0f; }
                    break;
                case Leg.Waiting:
                    SetMoving(false); Face((to - from).normalized, dt); _y = yFrom; _timer += dt; _ask -= dt; if (_ask > 0f) break; _ask = 0.25f;
                    if (w.traffic == null || _timer > CrowdRules.KerbPatience) { _leg = Leg.GiveUp; break; }
                    if (w.hasCar && !CrowdRules.PlayerLetsCross(from, to, w.carPos, w.CarVelocity)) break;
                    if (!w.traffic.MayStep(_cross)) break;
                    _traffic = w.traffic; _counted = _cross; _traffic.AddPeople(_cross, 1); _leg = Leg.OnStripes; _held = 0f; _via = 0;
                    break;
                case Leg.OnStripes:
                {
                    Vector2 way = (to - from).normalized, off = new Vector2(way.y, -way.x) * (_fromA ? _crossOff : -_crossOff), v1 = (_fromA ? c.stripeA : c.stripeB) + off, v2 = (_fromA ? c.stripeB : c.stripeA) + off, next = _via == 0 ? v1 : _via == 1 ? v2 : to;
                    var act = w.hasCar ? CrowdRules.React(Position2, (to - from).normalized, w.carPos, w.carForward, w.CarVelocity) : CrowdRules.Reaction.Go;
                    if (act == CrowdRules.Reaction.Hold) { SetMoving(false); Face((to - from).normalized, dt); _held += dt; if (_held > 6f) { _held = 0f; _fromA = !_fromA; _via = 2 - _via; } }
                    else
                    {
                        if (act == CrowdRules.Reaction.Go) { SetPace(Mathf.Min(1.2f, CrowdRules.CrossSpeed / _speed)); _held = 0f; } else SetPace(CrowdRules.HurrySpeed / _speed);
                        if (act == CrowdRules.Reaction.Back) GoTo(_via == 0 ? from : _via == 1 ? v1 : v2, dt); else if (GoTo(next, dt) && ++_via > 2) { LeaveStripes(); SetPace(1f); _leg = Leg.ToPath; }
                    }
                    // down the kerb and up again
                    float d0 = Vector2.Distance(Position2, from), d1 = Vector2.Distance(Position2, to); _y = Mathf.Max(Mathf.Lerp(yFrom, c.roadY, (d0 - 0.35f) / 0.3f), Mathf.Lerp(yTo, c.roadY, (d1 - 0.35f) / 0.3f));
                    break;
                }
                default:
                {
                    bool toA = _leg == Leg.GiveUp ? _fromA : !_fromA; int chain = toA ? c.chainA : c.chainB; float s = toA ? c.sA : c.sB, len = w.paths.ChainLength(chain);
                    w.paths.PointAt(chain, s, out var p, out _, out var o); int dir = s < 4f ? 1 : s > len - 4f ? -1 : Hash01(Party * 31 + _cross) < 0.5f ? 1 : -1; float side = float.IsNaN(_home) ? LateralFor(dir) : _home;
                    _y = Mathf.MoveTowards(_y, w.paths.HeightAt(chain, s), 0.4f * dt);
                    if (GoTo(p + o * side, dt)) { _chain = chain; _s = s; _dir = dir; _lat = _latTarget = side; State = Mode.Walk; _cross = -1; _noCross = 25f; _poi = -1; _hasFace = false; }
                    break;
                }
            }
            transform.SetPositionAndRotation(new Vector3(Position2.x, _y, Position2.y), Quaternion.LookRotation(new Vector3(_faceDir.x, 0f, _faceDir.y)));
        }

        /// <summary>Walking from s to ns: is there a zebra here, and does this party take it?</summary>
        bool TakeCrossing(CrowdWorld w, float s, float ns, float len, bool closed)
        {
            if (w.endsOf == null || w.traffic == null || _noCross > 0f || Leaving) return false; var ends = w.endsOf[_chain]; if (ends == null) return false; bool atEnd = !closed && (ns <= 0f || ns >= len);
            for (int i = 0; i < ends.Count; i++)
            {
                var e = ends[i]; if (!(atEnd ? Mathf.Abs(e.s - Mathf.Clamp(ns, 0f, len)) < 4f : Crossed(s, ns, e.s, len, closed))) continue;
                if (Hash01(Party * 7919 + e.crossing * 131 + 5) > (atEnd ? 0.85f : 0.5f)) { _noCross = 6f; continue; }
                BeginCross(w, e.crossing, e.a, float.IsNaN(_home) ? 0.6f * (Hash01(PoolIndex * 77 + e.crossing) - 0.5f) : _home, false); return true;
            }
            return false;
        }
    }
}
