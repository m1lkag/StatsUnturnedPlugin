using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;

namespace PlayerStatistics.Models
{
    /// <summary>XmlSerializer не умеет Dictionary, поэтому словари хранятся как список пар.</summary>
    public class NamedCount
    {
        [XmlAttribute("Name")]
        public string Name = "";

        [XmlAttribute("Count")]
        public int Count;

        public NamedCount() { }

        public NamedCount(string name, int count)
        {
            Name = name;
            Count = count;
        }
    }

    public class PlayerStats
    {
        public ulong SteamId { get; set; }
        public string Name { get; set; } = "";
        public DateTime FirstJoinUtc { get; set; }
        public DateTime LastSeenUtc { get; set; }
        public int Sessions { get; set; }
        public long PlaytimeSeconds { get; set; }

        public int KillsPlayers { get; set; }
        public int KillsZombies { get; set; }
        public int KillsMegaZombies { get; set; }
        public int KillsAnimals { get; set; }
        public int Deaths { get; set; }
        public int Headshots { get; set; }
        public int ShotsFired { get; set; }
        public int ShotsHit { get; set; }

        public int FoundItems { get; set; }
        public int FoundResources { get; set; }
        public int FoundFish { get; set; }
        public int FoundPlants { get; set; }
        public int Crafts { get; set; }

        [XmlIgnore]
        public Dictionary<string, int> DeathCauses { get; set; } = new Dictionary<string, int>();

        [XmlIgnore]
        public Dictionary<string, int> OtherStats { get; set; } = new Dictionary<string, int>();

        // --- представление словарей для XML ---

        [XmlArray("DeathCausesList")]
        [XmlArrayItem("Item")]
        public NamedCount[] DeathCausesData
        {
            get { return DeathCauses.Select(kv => new NamedCount(kv.Key, kv.Value)).ToArray(); }
            set { DeathCauses = ToDictionary(value); }
        }

        [XmlArray("OtherStatsList")]
        [XmlArrayItem("Item")]
        public NamedCount[] OtherStatsData
        {
            get { return OtherStats.Select(kv => new NamedCount(kv.Key, kv.Value)).ToArray(); }
            set { OtherStats = ToDictionary(value); }
        }

        private static Dictionary<string, int> ToDictionary(NamedCount[] items)
        {
            var dict = new Dictionary<string, int>();
            if (items == null) return dict;
            foreach (var item in items)
            {
                if (item != null && !string.IsNullOrEmpty(item.Name))
                    dict[item.Name] = item.Count;
            }
            return dict;
        }
    }

    public class StatsData
    {
        public List<PlayerStats> Players { get; set; } = new List<PlayerStats>();
    }
}
