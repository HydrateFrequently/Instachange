using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Sizes that gave the best layout of a type at an angle on flat ground, found outside the game with 900 tries each (2026-12-25: two straight highways with
    /// three lanes and a gap of 24 m, or five lanes where that is noted). Good places are rare for these types: from random starts a Turbine came out 600 to 1,770 m wide. The search begins with
    /// these and goes on from there, so other places, bends and wishes still get their own answer. Those of the Turbine (2026-12-26) are for
    /// loops from oval to round, so that every value of sweep_roundness finds a small one. They are tried with the roundness that was asked for.
    /// </summary>
    internal static class Starts
    {
        private static readonly string[] s_All =
        {
            "Cloverstack|60|loop_radius=70.4,loop_stretch=0.8,outer_radius=227.7,flyover_radius=203.8,flyover_lead=211.8,swing=7.2,swing_radius=291.2,split=122.4,corners=0",
            "Cloverstack|75|loop_radius=90,loop_stretch=0,outer_radius=216.7,flyover_radius=196,flyover_lead=117.7,swing=1.5,swing_radius=192.5,split=147.5,corners=0",
            "Cloverstack|90|loop_radius=89.5,loop_stretch=28.2,outer_radius=216.2,flyover_radius=190.2,flyover_lead=28.6,swing=7.3,swing_radius=298.3,split=157.8,corners=1",
            "Cloverstack|90|loop_radius=56,loop_stretch=64.6,outer_radius=231.6,flyover_radius=270.8,flyover_lead=218.2,swing=17.4,swing_radius=218.4,split=146.6,corners=0", // five lanes
            "Cloverstack|105|loop_radius=73,loop_stretch=0,outer_radius=207.9,flyover_radius=174.3,flyover_lead=85.9,swing=10.9,swing_radius=262.5,split=99.3,corners=0",
            "Cloverstack|120|loop_radius=90,loop_stretch=0,outer_radius=216.9,flyover_radius=158.3,flyover_lead=207,swing=6.6,swing_radius=337.9,split=132.7,corners=1",
            "Stack|60|outer_radius=247.9,flyover_radius=181.3,flyover_lead=177.8,swing=6.9,swing_radius=347.1,split=101.6",
            "Stack|75|outer_radius=254.6,flyover_radius=163.7,flyover_lead=278.5,swing=0.7,swing_radius=314.8,split=183.5",
            "Stack|90|outer_radius=126.3,flyover_radius=169.8,flyover_lead=257.8,swing=0,swing_radius=295.2,split=190",
            "Stack|105|outer_radius=199,flyover_radius=161.1,flyover_lead=261.6,swing=0,swing_radius=169.8,split=153",
            "Stack|120|outer_radius=194.9,flyover_radius=181.1,flyover_lead=173.2,swing=4.9,swing_radius=360,split=76.8",
            "Turbine|60|sweep_size=197.7,sweep_roundness=50,outer_radius=190.5,swing=20.9,swing_radius=231.5,split=94.1",
            "Turbine|60|sweep_size=236.6,sweep_roundness=20,outer_radius=257.3,swing=21.9,swing_radius=285.1,split=95.3",
            "Turbine|60|sweep_size=230.9,sweep_roundness=65,outer_radius=200.8,swing=22.3,swing_radius=222.9,split=125.7",
            "Turbine|60|sweep_size=248.4,sweep_roundness=80,outer_radius=200.3,swing=26.9,swing_radius=194.1,split=114.6",
            "Turbine|75|sweep_size=176.6,sweep_roundness=25,outer_radius=227.8,swing=16,swing_radius=283.6,split=95.9",
            "Turbine|75|sweep_size=216.3,sweep_roundness=50,outer_radius=213.1,swing=16.4,swing_radius=291.5,split=170.5",
            "Turbine|75|sweep_size=267.7,sweep_roundness=80,outer_radius=155.4,swing=16,swing_radius=184.1,split=130.3",
            "Turbine|75|sweep_size=316.1,sweep_roundness=50,outer_radius=148.5,swing=13.5,swing_radius=342.7,split=186.7|two lanes",
            "Turbine|90|sweep_size=171.8,sweep_roundness=25,outer_radius=246.4,swing=16,swing_radius=331,split=78.2",
            "Turbine|90|sweep_size=191,sweep_roundness=50,outer_radius=260,swing=17,swing_radius=267,split=121.5",
            "Turbine|90|sweep_size=227.1,sweep_roundness=80,outer_radius=253.3,swing=22.3,swing_radius=234.7,split=102.9",
            "Turbine|90|sweep_size=223.7,sweep_roundness=95,outer_radius=224.3,swing=19,swing_radius=232.9,split=128.9",
            "Turbine|90|sweep_size=166.2,sweep_roundness=19,outer_radius=217.2,swing=26.6,swing_radius=288.1,split=79.1", // the smallest
            "Turbine|90|sweep_size=261.4,sweep_roundness=30,outer_radius=250,swing=16,swing_radius=325.4,split=187.2", // five lanes
            "Turbine|90|sweep_size=295,sweep_roundness=78.1,outer_radius=185.4,swing=11.6,swing_radius=348.8,split=164.3", // room to put one ramp on another level
            "Turbine|90|sweep_size=381.9,sweep_roundness=47.1,outer_radius=93.9,swing=46.1,swing_radius=166.3,split=124", // room to put one ramp on another level
            "Turbine|105|sweep_size=176.6,sweep_roundness=25,outer_radius=227.8,swing=16,swing_radius=283.6,split=95.9",
            "Turbine|105|sweep_size=216.3,sweep_roundness=50,outer_radius=213.1,swing=16.4,swing_radius=291.5,split=170.5",
            "Turbine|105|sweep_size=267.7,sweep_roundness=80,outer_radius=155.4,swing=16,swing_radius=184.1,split=130.3",
            "Turbine|105|sweep_size=316.1,sweep_roundness=50,outer_radius=148.5,swing=13.5,swing_radius=342.7,split=186.7|two lanes",
            "Turbine|120|sweep_size=197.7,sweep_roundness=50,outer_radius=190.5,swing=20.9,swing_radius=231.5,split=94.1",
            "Turbine|120|sweep_size=236.6,sweep_roundness=20,outer_radius=257.3,swing=21.9,swing_radius=285.1,split=95.3",
            "Turbine|120|sweep_size=230.9,sweep_roundness=65,outer_radius=200.8,swing=22.3,swing_radius=222.9,split=125.7",
            "Turbine|120|sweep_size=248.4,sweep_roundness=80,outer_radius=200.3,swing=26.9,swing_radius=194.1,split=114.6",
            "Three flyovers and a loop|60|loop_radius=80.1,loop_stretch=0,outer_radius=225.5,flyover_radius=177.3,flyover_lead=182.4,swing=5.9,swing_radius=282.2,split=170.8,corners=1",
            "Three flyovers and a loop|75|loop_radius=90,loop_stretch=11.3,outer_radius=240.6,flyover_radius=164.3,flyover_lead=250,swing=0,swing_radius=237.8,split=157.9,corners=0",
            "Three flyovers and a loop|90|loop_radius=90,loop_stretch=49.8,outer_radius=163.7,flyover_radius=206,flyover_lead=0.8,swing=8.1,swing_radius=334.1,split=154,corners=3",
            "Three flyovers and a loop|105|loop_radius=51.1,loop_stretch=0.8,outer_radius=214.1,flyover_radius=146.3,flyover_lead=215,swing=0,swing_radius=360,split=128.5,corners=3",
            "Three flyovers and a loop|120|loop_radius=90,loop_stretch=0,outer_radius=136.5,flyover_radius=176.1,flyover_lead=212.8,swing=0,swing_radius=219.1,split=150.6,corners=3",
            "Three loops and a flyover|60|loop_radius=50,loop_stretch=30.7,outer_radius=147.3,flyover_radius=188.7,flyover_lead=190,swing=0.8,swing_radius=338.6,split=175,cd_gap=19.4,cd_lead=245,corners=2",
            "Three loops and a flyover|75|loop_radius=57,loop_stretch=0,outer_radius=182,flyover_radius=156.8,flyover_lead=42.7,swing=5.7,swing_radius=281.9,split=187,cd_gap=13.5,cd_lead=245,corners=0",
            "Three loops and a flyover|90|loop_radius=50.4,loop_stretch=2.8,outer_radius=208,flyover_radius=143.7,flyover_lead=55.2,swing=21.5,swing_radius=185.6,split=159.1,cd_gap=10,cd_lead=245,corners=0",
            "Three loops and a flyover|105|loop_radius=50,loop_stretch=8.1,outer_radius=172.1,flyover_radius=157,flyover_lead=189.6,swing=7.3,swing_radius=309.9,split=78.7,cd_gap=17,cd_lead=245,corners=3",
            "Three loops and a flyover|120|loop_radius=50,loop_stretch=35.4,outer_radius=211.3,flyover_radius=252,flyover_lead=109,swing=9.7,swing_radius=238.3,split=132.4,cd_gap=17.4,cd_lead=245,corners=0",
            "Stack, one end shared|60|outer_radius=233,flyover_radius=168.3,flyover_lead=200.4,swing=5.8,swing_radius=342.3,split=70",
            "Stack, one end shared|75|outer_radius=260,flyover_radius=159,flyover_lead=264.9,swing=0,swing_radius=161.7,split=98.9",
            "Stack, one end shared|90|outer_radius=104.9,flyover_radius=162,flyover_lead=249.7,swing=0.8,swing_radius=185.1,split=180.1",
            "Stack, one end shared|90|outer_radius=243.6,flyover_radius=160.8,flyover_lead=251.3,swing=0.4,swing_radius=146.5,split=177.9",
            "Stack, one end shared|105|outer_radius=240.3,flyover_radius=163.3,flyover_lead=236,swing=0.3,swing_radius=140,split=84.3",
            "Stack, one end shared|120|outer_radius=259,flyover_radius=212.2,flyover_lead=155.3,swing=13.6,swing_radius=151.3,split=70",
            "Stack, one end shared|120|outer_radius=182.9,flyover_radius=183.1,flyover_lead=190,swing=7.5,swing_radius=261,split=70",
        };

        /// <summary>Values for the sizes of a type, those for the nearest angle first. skip: so many of the nearest are left out, for another variant. lanes: those of the ramps; some are only for ramps with two.</summary>
        public static List<double[]> For(string type, double angle, Knob[] knobs, int skip, int lanes = 1)
        {
            // A Stack that shares only its exits or only its entries needs other sizes.
            var ends = knobs.Where(k => k.name == Crossings.kExits || k.name == Crossings.kEntries).ToList(); if (ends.Count == 2 && ends[0].usual != ends[1].usual && s_All.Any(l => l.StartsWith(type + ", one end shared|", StringComparison.Ordinal))) type += ", one end shared";
            var all = s_All.Select(l => l.Split('|')).Where(l => l[0] == type && (l.Length < 4 || lanes == 2)).OrderBy(l => Math.Abs(double.Parse(l[1], CultureInfo.InvariantCulture) - angle)).Select(l => l[2].Split(',').Select(p => p.Split('=')).ToDictionary(p => p[0], p => double.Parse(p[1], CultureInfo.InvariantCulture))).ToList();
            return all.Skip(skip % (all.Count + 1)).Select(v => knobs.Select(k => v.TryGetValue(k.name, out double x) ? Math.Max(k.from, Math.Min(k.to, x)) : k.usual).ToArray()).ToList();
        }
    }
}
