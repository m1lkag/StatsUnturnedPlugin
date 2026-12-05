using System;
using System.Threading;
using PlayerStatistics.Services;
using Rocket.Core.Plugins;
using Rocket.Unturned;
using Rocket.Unturned.Player;
using SDG.Unturned;
using Steamworks;
using Logger = Rocket.Core.Logging.Logger;

namespace PlayerStatistics
{
    public class PlayerStatsPlugin : RocketPlugin<PlayerStatsConfiguration>
    {
        public static PlayerStatsPlugin Instance { get; private set; }

        public StatsService Stats { get; private set; }

        private Timer _autosave;

        protected override void Load()
        {
            Instance = this;

            Stats = new StatsService();
            Stats.Initialize(Directory);
            Stats.Load();

            U.Events.OnPlayerConnected += OnPlayerConnected;
            U.Events.OnPlayerDisconnected += OnPlayerDisconnected;
            PlayerLife.onPlayerDied += OnPlayerDied;

            // Встроенные счётчики Unturned (убийства зомби, хедшоты, находки и т.д.)
            Player.onPlayerStatIncremented += OnStatIncremented;

            // Игроки, уже находящиеся на сервере (например, после перезагрузки плагина)
            foreach (SteamPlayer client in Provider.clients)
            {
                Stats.OnConnected(client.playerID.steamID.m_SteamID, client.playerID.characterName);
            }

            TimeSpan period = TimeSpan.FromMinutes(Math.Max(1, Configuration.Instance.AutosaveMinutes));
            _autosave = new Timer(_ =>
            {
                try { Stats.Save(); }
                catch (Exception ex) { Logger.LogException(ex, "PlayerStatistics: error while autosaving"); }
            }, null, period, period);

            Logger.Log("PlayerStatistics loaded.");
        }

        protected override void Unload()
        {
            U.Events.OnPlayerConnected -= OnPlayerConnected;
            U.Events.OnPlayerDisconnected -= OnPlayerDisconnected;
            PlayerLife.onPlayerDied -= OnPlayerDied;
            Player.onPlayerStatIncremented -= OnStatIncremented;

            if (_autosave != null) _autosave.Dispose();
            _autosave = null;

            try
            {
                Stats.CloseAllSessions();
                Stats.Save();
            }
            catch (Exception ex)
            {
                Logger.LogException(ex, "PlayerStatistics: error while saving on unload");
            }

            Instance = null;
        }

        private void OnPlayerConnected(UnturnedPlayer player)
        {
            Stats.OnConnected(player.CSteamID.m_SteamID, player.CharacterName);
        }

        private void OnPlayerDisconnected(UnturnedPlayer player)
        {
            Stats.OnDisconnected(player.CSteamID.m_SteamID);
        }

        private void OnPlayerDied(PlayerLife sender, EDeathCause cause, ELimb limb, CSteamID instigator)
        {
            try
            {
                Stats.AddDeath(sender.player.channel.owner.playerID.steamID.m_SteamID, cause.ToString());
            }
            catch (Exception ex)
            {
                Logger.LogException(ex, "PlayerStatistics: failed to record death");
            }
        }

        private void OnStatIncremented(Player player, EPlayerStat stat)
        {
            // ToString(), чтобы сборка не ломалась, если в вашей версии игры нет какого-то значения enum
            Stats.AddStat(player.channel.owner.playerID.steamID.m_SteamID, stat.ToString());
        }
    }
}
