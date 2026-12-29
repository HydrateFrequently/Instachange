using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Game.Simulation;
using Unity.Entities;
using Unity.Mathematics;

namespace Instachange
{
    /// <summary>
    /// Keeps what the player set with the Median Controller mod: surfaces, end caps, connected medians and drawn ones. That mod forgets them as soon as their road goes, and an
    /// interchange replaces roads. So they are noted before, and some frames later given to the roads that lie there then: after building, and after taking it back.
    /// That mod keeps all of it in lists on the city, which it saves. The rows are put back there, and it is told to read them again, as after loading. See docs/game.md, "Medians".
    /// </summary>
    internal sealed partial class MedianKeeper
    {
        private static readonly string[] s_Lists = { "surfaces", "caps", "pairs", "drawn", "corners" };

        private readonly World m_World;
        /// <summary>That mod's lists as they are now, to read and to write.</summary>
        private readonly Func<string, List<object>> m_Read;
        private readonly Action<string, List<object>> m_Write;
        private readonly Medians m_Roads;
        /// <summary>The rows of that mod's lists that have to do with the roads noted, each as that mod has it.</summary>
        private readonly Dictionary<string, List<object>> m_Rows = new Dictionary<string, List<object>>();

        internal MedianKeeper(World world, Medians roads, Func<string, List<object>> read, Action<string, List<object>> write)
        {
            m_World = world; m_Roads = roads; m_Read = read; m_Write = write; Func<string, string, List<object>> of = (list, road) => read(list).Where(r => roads.Knows(Road(r, road))).ToList();
            m_Rows["surfaces"] = of("surfaces", "Edge"); m_Rows["caps"] = of("caps", "Edge"); m_Rows["pairs"] = of("pairs", "EdgeA").Where(r => roads.Knows(Road(r, "EdgeB"))).ToList(); m_Rows["drawn"] = of("drawn", "Edge");
            var ids = new HashSet<int>(m_Rows["drawn"].Select(r => Of<int>(r, "Id"))); m_Rows["corners"] = read("corners").Where(r => ids.Contains(Of<int>(r, "Id"))).ToList();
        }

        private static Entity Home(World world) => world.GetOrCreateSystemManaged<CitySystem>().City;

        private static OtherMod Mod_ => OtherMod.Medians;
        private static Id I(object e) { var x = (Entity)e; return new Id(x.Index, x.Version); }
        private static Id Road(object row, string field) => I(OtherMod.Get(row, field));
        private static T Of<T>(object row, string path) => (T)OtherMod.Get(row, path);
        private static object Copy(object row) => RuntimeHelpers.GetObjectValue(row);

        /// <summary>Before the game builds. Null when there is nothing to keep, or that mod is not there.</summary>
        public static MedianKeeper Note(World world, IEnumerable<Id> gone, IEnumerable<Id> joins, ICity city)
        {
            try
            {
                if (!Mod_.On || world.GetExistingSystemManaged(Mod_.Type("system")) == null) return null;
                var em = world.EntityManager; if (Home(world) == Entity.Null) return null; Func<string, List<object>> read = l => Mod_.Rows(em, l, Home(world)); if (s_Lists.All(l => read(l).Count == 0)) return null;
                var k = new MedianKeeper(world, new Medians(gone, joins, city), read, (l, rows) => Mod_.PutRows(em, l, Home(world), rows));
                return k.m_Rows.Values.All(l => l.Count == 0) ? null : k;
            }
            catch (Exception e) { Mod_.Fail(e); return null; }
        }

        /// <summary>Some frames after the game has built. What that mod still has stays as it is.</summary>
        public void Put(ICity city)
        {
            if (!Mod_.On) return;
            try
            {
                var system = m_World.GetExistingSystemManaged(Mod_.Type("system")); if (Home(m_World) == Entity.Null || system == null) return;
                int surfaces = Surfaces(city), caps = Caps(city), pairs = Pairs(city), drawn = Drawn(city); if (surfaces + caps + pairs + drawn == 0) return;
                if (surfaces > 0) OtherMod.Set(system, "m_SegmentSurfacesLoaded", false);
                if (caps > 0) OtherMod.Set(system, "m_StylesLoaded", false);
                if (drawn > 0) Mod_.Run("system", "ResetManualRuntime", system); // it would add the corners a second time to those that it knows
                OtherMod.Set(system, "m_Dirty", true); Mod.log.Info($"Median Controller: kept {surfaces} surfaces, {caps} end caps, {pairs} connections, {drawn} drawn medians");
            }
            catch (Exception e) { Mod_.Fail(e); }
        }

        /// <summary>The surface of a median belongs to a whole road, so every piece of it gets it.</summary>
        internal int Surfaces(ICity city)
        {
            var now = m_Read("surfaces"); var have = new HashSet<Tuple<Id, int>>(now.Select(r => Tuple.Create(Road(r, "Edge"), Of<int>(r, "Median.Ordinal")))); int n = 0;
            foreach (var row in m_Rows["surfaces"])
            {
                var was = Road(row, "Edge"); if (city.Alive(was)) continue; int which = Of<int>(row, "Median.Ordinal"); bool middle = math.abs(Of<float>(row, "Median.NormalizedCenter")) < 0.001f;
                // On a road that runs the other way round, a median beside the middle is on the other side and has another number.
                foreach (var p in m_Roads.Along(was, city)) if ((!p.Value || middle) && have.Add(Tuple.Create(p.Key, which))) { var r = Copy(row); OtherMod.Set(r, "Edge", Definitions.To(p.Key)); now.Add(r); n++; }
            }
            if (n > 0) m_Write("surfaces", now); return n;
        }

        private static Tuple<Id, bool, int> Key(object row, string road, string anchor) => Tuple.Create(Road(row, road), Of<bool>(row, anchor + ".End"), Of<int>(row, anchor + ".Ordinal"));

        /// <summary>Seen from the node a median has the same number and place, whichever way the road runs. So only the end changes.</summary>
        private static void Move(object row, string road, string anchor, Medians.End to) { OtherMod.Set(row, road, Definitions.To(to.road)); OtherMod.Set(row, anchor + ".End", to.end); }

        internal int Caps(ICity city)
        {
            var now = m_Read("caps"); int n = 0;
            foreach (var row in m_Rows["caps"])
            {
                var was = Key(row, "Edge", "Anchor"); bool longer = Of<bool>(row, "ExtendIntoIntersection"); if (city.Alive(was.Item1) && !longer) continue; var to = m_Roads.Now(was.Item1, was.Item2, city); if (to == null) continue;
                var r = Copy(row); Move(r, "Edge", "Anchor", to.Value); OtherMod.Set(r, "Node", Definitions.To(to.Value.node)); var key = Key(r, "Edge", "Anchor"); int at = now.FindIndex(o => Key(o, "Edge", "Anchor").Equals(key));
                // Where only the neighbour went, that mod keeps the cap but no longer runs it on into the junction.
                if (at < 0) now.Add(r); else if (longer && !Of<bool>(now[at], "ExtendIntoIntersection")) now[at] = r; else continue; n++;
            }
            if (n > 0) m_Write("caps", now); return n;
        }

        internal int Pairs(ICity city)
        {
            var now = m_Read("pairs"); var have = new HashSet<Tuple<Id, bool, int>>(now.SelectMany(r => new[] { Key(r, "EdgeA", "AnchorA"), Key(r, "EdgeB", "AnchorB") })); int n = 0;
            foreach (var row in m_Rows["pairs"])
            {
                Medians.End? a = m_Roads.Now(Road(row, "EdgeA"), Of<bool>(row, "AnchorA.End"), city), b = m_Roads.Now(Road(row, "EdgeB"), Of<bool>(row, "AnchorB.End"), city); if (a == null || b == null || !a.Value.node.Equals(b.Value.node) || a.Value.road.Equals(b.Value.road)) continue;
                var r = Copy(row); Move(r, "EdgeA", "AnchorA", a.Value); Move(r, "EdgeB", "AnchorB", b.Value); OtherMod.Set(r, "PairId", 0UL); // that mod gives it a new number
                var one = Key(r, "EdgeA", "AnchorA"); var other = Key(r, "EdgeB", "AnchorB"); if (have.Contains(one) || have.Contains(other)) continue; have.Add(one); have.Add(other); now.Add(r); n++;
            }
            if (n > 0) m_Write("pairs", now); return n;
        }

        internal int Drawn(ICity city)
        {
            var now = m_Read("drawn"); var corners = m_Read("corners"); int n = 0;
            for (int i = 0; i < m_Rows["drawn"].Count; i++)
            {
                var row = m_Rows["drawn"][i]; int id = Of<int>(row, "Id"); var was = Key(row, "Edge", "Anchor"); var to = m_Roads.Now(was.Item1, was.Item2, city);
                if (to == null || now.Any(o => Of<int>(o, "Id") == id && Road(o, "Edge").Equals(to.Value.road))) continue; var mine = m_Rows["corners"].Where(c => Of<int>(c, "Id") == id).ToList();
                if (now.Any(o => Of<int>(o, "Id") == id))
                {
                    int free = now.Concat(m_Rows["drawn"]).Max(o => Of<int>(o, "Id")) + 1; OtherMod.Set(row, "Id", free); foreach (var c in mine) OtherMod.Set(c, "Id", free); // the note as well: it is asked again when the interchange is taken back
                }
                var r = Copy(row); Move(r, "Edge", "Anchor", to.Value); OtherMod.Set(r, "Node", Definitions.To(to.Value.node)); now.Add(r); n++;
                float3 off = Definitions.To(m_Roads.At(was.Item1, was.Item2)) - Definitions.To(to.Value.at);
                foreach (var corner in mine)
                {
                    // A corner can hang on a line of a road or junction that is another one now. Its place is noted too, so it stays there. 1 and 2 are the corners of the median itself.
                    var c = Copy(corner); OtherMod.Set(c, "Offset", Of<float3>(c, "Offset") + off); if (Of<int>(c, "Kind") > 2) { OtherMod.Set(c, "Kind", 0); foreach (string f in new[] { "RefA", "RefB" }) OtherMod.Set(c, f, Activator.CreateInstance(OtherMod.Get(c, f).GetType())); }
                    corners.Add(c);
                }
            }
            if (n > 0) { m_Write("drawn", now); m_Write("corners", corners); } return n;
        }
    }
}
