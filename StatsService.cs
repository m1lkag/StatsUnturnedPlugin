using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using PlayerStatistics.Models;
using Logger = Rocket.Core.Logging.Logger;

namespace PlayerStatistics.Services
{
    public class StatsService
    {
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(StatsData));

        private readonly object _lock = new object();
        private readonly object _fileLock = new object();
        private readonly Dictionary<ulong, PlayerStats> _players = new Dictionary<ulong, PlayerStats>();
        private readonly Dictionary<ulong, DateTime> _sessionStart = new Dictionary<ulong, DateTime>();
        private string _directory;

        private string DataPath { get { return Path.Combine(_directory, "stats.xml"); } }

        public void Initialize(string directory)
        {
            _directory = directory;
            Directory.CreateDirectory(directory);
        }

        public void Load()
        {
            if (_directory == null || !File.Exists(DataPath)) return;

            StatsData data = null;
            try
            {
                using (var fs = File.OpenRead(DataPath))
                {
                    data = Serializer.Deserialize(fs) as StatsData;
                }
            }
            catch (Exception ex)
            {
                // Битый файл не затираем: делаем копию и стартуем с пустой базы
                string backup = Path.Combine(_directory, "stats.corrupt." + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xml");
                try { File.Copy(DataPath, backup, true); } catch { }
                Logger.LogException(ex, "PlayerStatistics: stats.xml is corrupted, backup saved to " + backup);
                return;
            }

            if (data == null) return;

            lock (_lock)
            {
                _players.Clear();
                foreach (var p in data.Players) _players[p.SteamId] = p;
            }
        }

        public void Save()
        {
            if (_directory == null) return;

            StatsData snapshot;
            lock (_lock)
            {
                // Учитываем время текущих сессий в снимке (сами сессии не закрываем)
                foreach (var id in _sessionStart.Keys)
                {
                    PlayerStats p;
                    if (_players.TryGetValue(id, out p)) p.LastSeenUtc = DateTime.UtcNow;
                }

                snapshot = new StatsData { Players = _players.Values.Select(Clone).ToList() };
                foreach (var p in snapshot.Players)
                {
                    DateTime start;
                    if (_sessionStart.TryGetValue(p.SteamId, out start))
                        p.PlaytimeSeconds += (long)(DateTime.UtcNow - start).TotalSeconds;
                }
            }

            lock (_fileLock)
            {
                string tmp = DataPath + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    Serializer.Serialize(fs, snapshot);
                }
                if (File.Exists(DataPath)) File.Delete(DataPath);
                File.Move(tmp, DataPath);
            }
        }

        public void OnConnected(ulong steamId, string name)
        {
            lock (_lock)
            {
                var p = GetOrCreate(steamId, name);
                p.Name = name;
                p.Sessions++;
                p.LastSeenUtc = DateTime.UtcNow;
                _sessionStart[steamId] = DateTime.UtcNow;
            }
        }

        public void OnDisconnected(ulong steamId)
        {
            lock (_lock) CloseSession(steamId);
        }

        public void CloseAllSessions()
        {
            lock (_lock)
            {
                foreach (var id in _sessionStart.Keys.ToList()) CloseSession(id);
            }
        }

        private void CloseSession(ulong steamId)
        {
            DateTime start;
            if (!_sessionStart.TryGetValue(steamId, out start)) return;

            PlayerStats p;
            if (_players.TryGetValue(steamId, out p))
            {
                p.PlaytimeSeconds += (long)(DateTime.UtcNow - start).TotalSeconds;
                p.LastSeenUtc = DateTime.UtcNow;
            }
            _sessionStart.Remove(steamId);
        }

        public void AddStat(ulong steamId, string statName)
        {
            lock (_lock)
            {
                var p = GetOrCreate(steamId, null);
                switch (statName)
                {
                    case "KILLS_PLAYERS": p.KillsPlayers++; break;
                    case "KILLS_ZOMBIES_NORMAL": p.KillsZombies++; break;
                    case "KILLS_ZOMBIES_MEGA": p.KillsMegaZombies++; break;
                    case "KILLS_ANIMALS": p.KillsAnimals++; break;
                    case "HEADSHOTS": p.Headshots++; break;
                    case "ACCURACY_SHOTS": p.ShotsFired++; break;
                    case "ACCURACY_HITS": p.ShotsHit++; break;
                    case "FOUND_ITEMS": p.FoundItems++; break;
                    case "FOUND_RESOURCES": p.FoundResources++; break;
                    case "FOUND_FISHES": p.FoundFish++; break;
                    case "FOUND_PLANTS": p.FoundPlants++; break;
                    case "FOUND_CRAFTS": p.Crafts++; break;
                    case "NONE": break;
                    default:
                        int c;
                        p.OtherStats.TryGetValue(statName, out c);
                        p.OtherStats[statName] = c + 1;
                        break;
                }
            }
        }

        public void AddDeath(ulong steamId, string cause)
        {
            lock (_lock)
            {
                var p = GetOrCreate(steamId, null);
                p.Deaths++;
                int c;
                p.DeathCauses.TryGetValue(cause, out c);
                p.DeathCauses[cause] = c + 1;
            }
        }

        // Возвращаем копии, чтобы можно было безопасно читать из другого потока.
        public PlayerStats FindBySteamId(ulong steamId)
        {
            lock (_lock)
            {
                PlayerStats p;
                return _players.TryGetValue(steamId, out p) ? Clone(p) : null;
            }
        }

        public PlayerStats Find(string query)
        {
            lock (_lock)
            {
                ulong id;
                PlayerStats byId;
                if (ulong.TryParse(query, out id) && _players.TryGetValue(id, out byId)) return Clone(byId);

                var found = _players.Values.FirstOrDefault(p => p.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
                    ?? _players.Values.FirstOrDefault(p => p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                return found == null ? null : Clone(found);
            }
        }

        public IReadOnlyList<PlayerStats> GetAll()
        {
            lock (_lock) return _players.Values.Select(Clone).ToList();
        }

        /// <summary>Общее время игры, включая текущую сессию.</summary>
        public long GetPlaytimeSeconds(PlayerStats stats)
        {
            lock (_lock)
            {
                long total = stats.PlaytimeSeconds;
                DateTime start;
                if (_sessionStart.TryGetValue(stats.SteamId, out start))
                    total += (long)(DateTime.UtcNow - start).TotalSeconds;
                return total;
            }
        }

        public string ExportToExcel(IEnumerable<PlayerStats> players, string fileNamePrefix)
        {
            string dir = Path.Combine(_directory, "exports");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileNamePrefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xlsx");
            ExcelExporter.Export(players.Select(p => (p, GetPlaytimeSeconds(p))).ToList(), path);
            return path;
        }

        /// <summary>Сбросить статистику одного игрока. Возвращает false, если игрока нет в базе.</summary>
        public bool Reset(ulong steamId)
        {
            lock (_lock)
            {
                PlayerStats old;
                if (!_players.TryGetValue(steamId, out old)) return false;

                bool online = _sessionStart.ContainsKey(steamId);
                _players[steamId] = new PlayerStats
                {
                    SteamId = steamId,
                    Name = old.Name,
                    FirstJoinUtc = DateTime.UtcNow,
                    LastSeenUtc = DateTime.UtcNow,
                    Sessions = online ? 1 : 0
                };
                if (online) _sessionStart[steamId] = DateTime.UtcNow;
                return true;
            }
        }

        /// <summary>
        /// Полностью очистить статистику всех игроков. Перед этим сохраняется резервная копия stats.backup.*.xml.
        /// Игроки, которые сейчас на сервере, остаются в базе с нулевой статистикой.
        /// Возвращает количество удалённых записей.
        /// </summary>
        public int ResetAll()
        {
            Save();
            BackupFile();

            int count;
            lock (_lock)
            {
                count = _players.Count;

                var online = new Dictionary<ulong, string>();
                foreach (var id in _sessionStart.Keys)
                {
                    PlayerStats p;
                    online[id] = _players.TryGetValue(id, out p) ? p.Name : null;
                }

                _players.Clear();
                foreach (var kv in online)
                {
                    var fresh = GetOrCreate(kv.Key, kv.Value);
                    fresh.Sessions = 1;
                    _sessionStart[kv.Key] = DateTime.UtcNow;
                }
            }

            Save();
            return count;
        }

        private void BackupFile()
        {
            lock (_fileLock)
            {
                if (_directory == null || !File.Exists(DataPath)) return;
                string backup = Path.Combine(_directory, "stats.backup." + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xml");
                File.Copy(DataPath, backup, true);
            }
        }

        private PlayerStats GetOrCreate(ulong steamId, string name)
        {
            PlayerStats p;
            if (!_players.TryGetValue(steamId, out p))
            {
                p = new PlayerStats
                {
                    SteamId = steamId,
                    Name = name ?? steamId.ToString(),
                    FirstJoinUtc = DateTime.UtcNow,
                    LastSeenUtc = DateTime.UtcNow
                };
                _players[steamId] = p;
            }
            return p;
        }

        private static PlayerStats Clone(PlayerStats s)
        {
            return new PlayerStats
            {
                SteamId = s.SteamId, Name = s.Name, FirstJoinUtc = s.FirstJoinUtc, LastSeenUtc = s.LastSeenUtc,
                Sessions = s.Sessions, PlaytimeSeconds = s.PlaytimeSeconds,
                KillsPlayers = s.KillsPlayers, KillsZombies = s.KillsZombies, KillsMegaZombies = s.KillsMegaZombies,
                KillsAnimals = s.KillsAnimals, Deaths = s.Deaths, Headshots = s.Headshots,
                ShotsFired = s.ShotsFired, ShotsHit = s.ShotsHit,
                FoundItems = s.FoundItems, FoundResources = s.FoundResources, FoundFish = s.FoundFish,
                FoundPlants = s.FoundPlants, Crafts = s.Crafts,
                DeathCauses = new Dictionary<string, int>(s.DeathCauses),
                OtherStats = new Dictionary<string, int>(s.OtherStats)
            };
        }
    }
}
