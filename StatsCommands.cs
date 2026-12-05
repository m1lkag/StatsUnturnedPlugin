using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PlayerStatistics.Models;
using PlayerStatistics.Services;
using Rocket.API;
using Rocket.Core;
using Rocket.Core.Utils;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;

namespace PlayerStatistics.Commands
{
    internal static class StatsFormat
    {
        public static string Time(long seconds)
        {
            var t = TimeSpan.FromSeconds(seconds);
            return (int)t.TotalHours + "h " + t.Minutes + "m";
        }

        public static void Say(IRocketPlayer caller, string message)
        {
            UnturnedChat.Say(caller, message);
        }

        public static bool Has(IRocketPlayer caller, string permission)
        {
            return R.Permissions.HasPermission(caller, new List<string> { permission });
        }

        public static void Print(IRocketPlayer caller, StatsService svc, PlayerStats s)
        {
            double kd = s.Deaths == 0 ? s.KillsPlayers : Math.Round((double)s.KillsPlayers / s.Deaths, 2);
            double acc = s.ShotsFired == 0 ? 0 : Math.Round(100.0 * s.ShotsHit / s.ShotsFired, 1);
            var inv = CultureInfo.InvariantCulture;

            Say(caller, "=== Statistics: " + s.Name + " ===");
            Say(caller, "Playtime: " + Time(svc.GetPlaytimeSeconds(s)) + " | Sessions: " + s.Sessions);
            Say(caller, "Kills: players " + s.KillsPlayers + ", zombies " + s.KillsZombies + ", mega " + s.KillsMegaZombies + ", animals " + s.KillsAnimals);
            Say(caller, "Deaths: " + s.Deaths + " | K/D: " + kd.ToString(inv) + " | Headshots: " + s.Headshots + " | Accuracy: " + acc.ToString(inv) + "%");
            Say(caller, "Found: items " + s.FoundItems + ", resources " + s.FoundResources + ", fish " + s.FoundFish + ", plants " + s.FoundPlants + " | Crafted: " + s.Crafts);
        }
    }

    public class CommandStats : IRocketCommand
    {
        public AllowedCaller AllowedCaller { get { return AllowedCaller.Both; } }
        public string Name { get { return "stats"; } }
        public string Help { get { return "Show a player's statistics"; } }
        public string Syntax { get { return "[name or SteamID]"; } }
        public List<string> Aliases { get { return new List<string> { "stat" }; } }
        public List<string> Permissions { get { return new List<string> { "playerstatistics.stats" }; } }

        public void Execute(IRocketPlayer caller, string[] command)
        {
            StatsService svc = PlayerStatsPlugin.Instance.Stats;
            PlayerStats target;

            if (command.Length == 0)
            {
                var player = caller as UnturnedPlayer;
                if (player == null)
                {
                    StatsFormat.Say(caller, "From the console, specify a player name or SteamID.");
                    return;
                }
                target = svc.FindBySteamId(player.CSteamID.m_SteamID);
            }
            else
            {
                // Чужую статистику можно смотреть только с правом playerstatistics.stats.others
                if (!StatsFormat.Has(caller, "playerstatistics.stats.others"))
                {
                    StatsFormat.Say(caller, "You do not have permission to view other players' statistics.");
                    return;
                }
                target = svc.Find(string.Join(" ", command));
            }

            if (target == null)
            {
                StatsFormat.Say(caller, "Statistics not found.");
                return;
            }

            StatsFormat.Print(caller, svc, target);
        }
    }

    public class CommandTop : IRocketCommand
    {
        public AllowedCaller AllowedCaller { get { return AllowedCaller.Both; } }
        public string Name { get { return "topstats"; } }
        public string Help { get { return "Top players by kills"; } }
        public string Syntax { get { return ""; } }
        public List<string> Aliases { get { return new List<string> { "top" }; } }
        public List<string> Permissions { get { return new List<string> { "playerstatistics.topstats" }; } }

        public void Execute(IRocketPlayer caller, string[] command)
        {
            int count = Math.Max(1, PlayerStatsPlugin.Instance.Configuration.Instance.TopCount);

            var top = PlayerStatsPlugin.Instance.Stats.GetAll()
                .OrderByDescending(p => p.KillsPlayers)
                .ThenByDescending(p => p.KillsZombies)
                .Take(count)
                .ToList();

            StatsFormat.Say(caller, "=== Top " + count + " by player kills ===");
            for (int i = 0; i < top.Count; i++)
            {
                StatsFormat.Say(caller, (i + 1) + ". " + top[i].Name
                    + " | Kills: " + top[i].KillsPlayers
                    + " | Deaths: " + top[i].Deaths
                    + " | HS: " + top[i].Headshots);
            }
        }
    }

    public class CommandStatsExport : IRocketCommand
    {
        public AllowedCaller AllowedCaller { get { return AllowedCaller.Both; } }
        public string Name { get { return "statsexport"; } }
        public string Help { get { return "Export statistics to Excel (.xlsx)"; } }
        public string Syntax { get { return "[all|name|SteamID]"; } }
        public List<string> Aliases { get { return new List<string> { "statsxlsx" }; } }
        public List<string> Permissions { get { return new List<string> { "playerstatistics.statsexport" }; } }

        public void Execute(IRocketPlayer caller, string[] command)
        {
            StatsService svc = PlayerStatsPlugin.Instance.Stats;
            List<PlayerStats> list;
            string prefix;

            if (command.Length == 0)
            {
                // Игрок экспортирует свою статистику
                var player = caller as UnturnedPlayer;
                if (player == null)
                {
                    StatsFormat.Say(caller, "From the console use: statsexport all");
                    return;
                }

                var me = svc.FindBySteamId(player.CSteamID.m_SteamID);
                if (me == null)
                {
                    StatsFormat.Say(caller, "Statistics not found.");
                    return;
                }
                list = new List<PlayerStats> { me };
                prefix = "stats_" + me.SteamId;
            }
            else
            {
                if (!StatsFormat.Has(caller, "playerstatistics.statsexport.others"))
                {
                    StatsFormat.Say(caller, "You do not have permission to export other players' / global statistics.");
                    return;
                }

                string arg = string.Join(" ", command);
                if (arg.Equals("all", StringComparison.OrdinalIgnoreCase))
                {
                    list = svc.GetAll().ToList();
                    prefix = "stats_all";
                }
                else
                {
                    var p = svc.Find(arg);
                    if (p == null)
                    {
                        StatsFormat.Say(caller, "Player not found.");
                        return;
                    }
                    list = new List<PlayerStats> { p };
                    prefix = "stats_" + p.SteamId;
                }
            }

            StatsFormat.Say(caller, "Exporting...");

            // Файл пишем в фоновом потоке, чтобы не вешать сервер, а ответ отправляем в основном.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string path = null;
                Exception error = null;
                try { path = svc.ExportToExcel(list, prefix); }
                catch (Exception ex) { error = ex; }

                TaskDispatcher.QueueOnMainThread(() =>
                {
                    try
                    {
                        if (error != null)
                        {
                            Rocket.Core.Logging.Logger.LogException(error, "PlayerStatistics: export failed");
                            StatsFormat.Say(caller, "Export failed, see server log.");
                        }
                        else
                        {
                            StatsFormat.Say(caller, "Excel file created on the server:");
                            StatsFormat.Say(caller, path);
                        }
                    }
                    catch { /* игрок мог выйти до окончания экспорта */ }
                });
            });
        }
    }

    public class CommandStatsReset : IRocketCommand
    {
        public AllowedCaller AllowedCaller { get { return AllowedCaller.Both; } }
        public string Name { get { return "statsreset"; } }
        public string Help { get { return "Reset statistics of a player or of everyone"; } }
        public string Syntax { get { return "<name|SteamID|all confirm>"; } }
        public List<string> Aliases { get { return new List<string>(); } }
        public List<string> Permissions { get { return new List<string> { "playerstatistics.statsreset" }; } }

        public void Execute(IRocketPlayer caller, string[] command)
        {
            StatsService svc = PlayerStatsPlugin.Instance.Stats;

            if (command.Length == 0)
            {
                StatsFormat.Say(caller, "Usage: /statsreset <name|SteamID>  or  /statsreset all confirm");
                return;
            }

            if (command[0].Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                if (command.Length < 2 || !command[1].Equals("confirm", StringComparison.OrdinalIgnoreCase))
                {
                    StatsFormat.Say(caller, "This deletes statistics of ALL players. To continue type: /statsreset all confirm");
                    return;
                }

                int removed = svc.ResetAll();
                StatsFormat.Say(caller, "All statistics cleared (" + removed + " records). A backup stats.backup.*.xml was saved in the plugin folder.");
                return;
            }

            var target = svc.Find(string.Join(" ", command));
            if (target == null)
            {
                StatsFormat.Say(caller, "Player not found.");
                return;
            }

            svc.Reset(target.SteamId);
            StatsFormat.Say(caller, "Statistics of " + target.Name + " (" + target.SteamId + ") have been reset.");
        }
    }
}
