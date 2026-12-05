using Rocket.API;

namespace PlayerStatistics
{
    public class PlayerStatsConfiguration : IRocketPluginConfiguration
    {
        // Как часто сохранять статистику на диск (минуты)
        public int AutosaveMinutes;

        // Сколько игроков показывать в /topstats
        public int TopCount;

        public void LoadDefaults()
        {
            AutosaveMinutes = 5;
            TopCount = 10;
        }
    }
}
