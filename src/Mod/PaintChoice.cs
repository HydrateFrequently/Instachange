using Colossal.Serialization.Entities;
using Game;

namespace Instachange
{
    /// <summary>
    /// The one place to ask whether roads are painted, and like where. A painter keeps the last Changes it has seen, and paints everything anew when it is another. A city that is opened needs
    /// all of its paint anyway, so Changes need not go up for it.
    /// </summary>
    internal static class PaintChoice
    {
        /// <summary>Whether players get to see road paint. While false its lines are not on the page, nothing is painted, and cities are saved without a trace of it.</summary>
        private const bool kReady = true;
        private static readonly PaintPick s_Pick = new PaintPick(kReady);

        public static bool Ready => kReady;
        public static bool On => s_Pick.On;
        public static Region Region => s_Pick.Region;
        public static int Changes => s_Pick.Changes;

        /// <summary>For the page in the options.</summary>
        internal static void Set(bool on, int start) => s_Pick.Set(on, start);
        internal static int Start => s_Pick.Start;
        internal static bool Pick(int number) => s_Pick.Pick(number);

        /// <summary>For the system that keeps the region with the city.</summary>
        internal static int City => s_Pick.City;
        internal static void Load(Purpose purpose, int number) { if (purpose == Purpose.LoadGame) s_Pick.Enter(number); else if (purpose == Purpose.NewGame) s_Pick.Enter(PaintPick.kNone); else s_Pick.Leave(); }

        /// <summary>The game saves every system that is there and can be saved, so while the feature isn't ready there is none.</summary>
        internal static void Register(UpdateSystem updateSystem) { if (Ready) updateSystem.World.GetOrCreateSystemManaged<PaintRegionSystem>(); }
    }

    /// <summary>
    /// Saves the region with the city. Read from the game's code, 1.7: each system has a part of its own in a save, with its name and length. A game without this mod skips a part whose name it
    /// doesn't know, and calls SetDefaults here when a city has no such part. The second name is one without the mod's version, in case the game doesn't find the first after an update.
    /// </summary>
    [FormerlySerializedAs("Instachange.PaintRegionSystem, Instachange")]
    public partial class PaintRegionSystem : GameSystemBase, IDefaultSerializable
    {
        private const int kVersion = 1;

        protected override void OnUpdate() { }

        /// <summary>Later versions may only add after the region: older ones read that far, and skip the rest of the block. A map gets no region, because cities start from it.</summary>
        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            var block = writer.Begin(); writer.Write(kVersion); writer.Write(writer.context.purpose == Purpose.SaveGame ? PaintChoice.City : PaintPick.kNone); writer.End(block);
        }

        /// <summary>First as if there were nothing, so that a part that can't be read doesn't leave the region of the city before.</summary>
        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            SetDefaults(reader.context); var block = reader.Begin(); reader.Read(out int _); reader.Read(out int number); reader.End(block); PaintChoice.Load(reader.context.purpose, number);
        }

        public void SetDefaults(Context context) => PaintChoice.Load(context.purpose, PaintPick.kNone);
    }
}
