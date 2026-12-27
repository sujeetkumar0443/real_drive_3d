using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>PROMPT_58: where cars may appear and disappear. Pure numbers, unit tested.</summary>
    public static class TrafficViewRules
    {
        /// <summary>In the picture a car may only appear or vanish from this distance on (dithered), or behind buildings.</summary>
        public const float OpenAppearDistance = 175f;
        /// <summary>A car that fades out is gone at this distance; no car is drawn beyond it.</summary>
        public const float ShownDistance = 225f;
        public const float HiddenAppearDistance = 45f, OutOfViewDistance = 40f, FillDistance = 35f, MaxRadius = 255f, DespawnRadius = 285f, FadeSeconds = 0.8f;
        /// <summary>Cars that should be seen in a street by day in the densest districts; fewer elsewhere (times the district factor).</summary>
        public const int WantedInView = 16;

        /// <summary>fill = the first pass after the picture was cut (level start, retry, teleport): the street is there from the first frame.</summary>
        public static bool MayAppear(float distance, bool inView, bool hidden, bool fill)
        {
            if (fill) return distance >= FillDistance;
            if (!inView) return distance >= OutOfViewDistance;
            return distance >= OpenAppearDistance || (hidden && distance >= HiddenAppearDistance);
        }

        /// <summary>May a car be taken away now without a visible pop (it still fades when it is in the picture)?</summary>
        public static bool MayVanish(float distance, bool inView, bool hidden) => !inView || hidden || distance >= OpenAppearDistance;
    }

    /// <summary>
    /// PROMPT_58: the places of the road lanes inside the ring round the player. Every road lane is cut into places 8 m apart once; the list of those inside the ring is renewed while the player moves,
    /// so a try never lands on a turn connector or on the other side of the city (the old pick over all lanes was refused in 97-99 % of the tries). No allocation after the start.
    /// </summary>
    public sealed class TrafficSpawnIndex
    {
        public struct Spot { public int lane; public float s; public Vector2 pos, dir; public float y; }
        public const float Step = 8f, StartMargin = 8f, EndMargin = 14f, Renew = 12f;

        readonly Spot[] _all; readonly int[] _near; Vector2 _centre; float _radius = -1f;
        public int Count { get; private set; }
        public int Total => _all.Length;
        public Spot this[int i] => _all[_near[i]];

        public TrafficSpawnIndex(LaneGraphData graph)
        {
            var list = new List<Spot>();
            foreach (var l in graph.lanes)
            {
                if (l.isConnector || l.Length < StartMargin + EndMargin + 4f) continue;
                for (float s = StartMargin; s <= l.Length - EndMargin; s += Step) list.Add(new Spot { lane = l.id, s = s, pos = l.PointAt(s), dir = l.DirectionAt(s), y = l.HeightAt(s) });
            }
            _all = list.ToArray(); _near = new int[_all.Length];
        }

        /// <summary>The list for this player position; costs nothing until the player has moved 12 m.</summary>
        public void Refresh(Vector2 player, float radius)
        {
            if (radius == _radius && (player - _centre).sqrMagnitude < Renew * Renew) return;
            _centre = player; _radius = radius; Count = 0; float r2 = radius * radius;
            for (int i = 0; i < _all.Length; i++) if ((_all[i].pos - player).sqrMagnitude <= r2) _near[Count++] = i;
        }

        /// <summary>A car here is in the picture at once or within seconds: ahead and coming (or not yet far), or on the player's own road behind him and driving his way.</summary>
        public static bool SoonSeen(in Spot spot, Vector2 player, Vector2 heading)
        {
            Vector2 d = spot.pos - player; float ahead = Vector2.Dot(d, heading), side = Mathf.Abs(d.x * heading.y - d.y * heading.x), along = Vector2.Dot(spot.dir, heading);
            if (ahead > side * 1.2f) return d.magnitude < TrafficViewRules.ShownDistance || Vector2.Dot(spot.dir, d) < 0f;
            return ahead < 0f && ahead > -170f && side < 14f && along > 0.8f;
        }

        /// <summary>How useful a car is here: in front of the player rather than behind, on the street he looks along, coming towards him; behind him mostly cars that follow. 0 = never.</summary>
        public static float Score(in Spot spot, Vector2 player, Vector2 heading)
        {
            Vector2 d = spot.pos - player; float dist = Mathf.Max(1f, d.magnitude), ahead = Vector2.Dot(d, heading) / dist, side = Mathf.Abs(d.x * heading.y - d.y * heading.x), towards = -Vector2.Dot(spot.dir, d) / dist;
            float score = ahead > 0f ? 0.7f + 0.9f * ahead : 0.5f;
            if (ahead > 0.5f && side < 14f) score *= 3.5f;                          // the road ahead
            if (towards > 0.3f) score *= ahead > -0.2f ? 1.6f : 1.5f;               // drives towards him, or follows behind
            else if (ahead < -0.2f) score *= 0.4f;                                  // behind and driving away: never seen
            return score;
        }
    }
}
