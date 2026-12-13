using System.ComponentModel;

namespace UltimateAFK
{
    public sealed class Config
    {
        public Config()
        {
            IsEnabled = true;
            Debug = false;
            AfkTime = 60;
            GraceTime = 15;
            NumBeforeKick = 2;
            TryReplace = true;
            IgnoreRemoteAdmin = true;
        }

        [Description("Whether UltimateAFK is enabled.")]
        public bool IsEnabled { get; set; }

        [Description("Enable verbose debug logging in the server console.")]
        public bool Debug { get; set; }

        [Description("Seconds of inactivity before an AFK warning countdown begins.")]
        public int AfkTime { get; set; }

        [Description("Grace period in seconds after the AFK warning before moving the player to Spectator.")]
        public int GraceTime { get; set; }

        [Description("Number of AFK replacements/moves in a session before kicking the player (0 = never kick).")]
        public int NumBeforeKick { get; set; }

        [Description("Attempt to replace AFK players with the longest-waiting Spectator, keeping role, HP, position, and inventory/ammo.")]
        public bool TryReplace { get; set; }

        [Description("Skip AFK checks for players who have Remote Admin access or Northwood staff status.")]
        public bool IgnoreRemoteAdmin { get; set; }
    }
}
