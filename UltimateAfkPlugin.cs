using System;
using LabApi.Features.Console;
using LabApi.Loader.Features.Plugins;

namespace UltimateAFK
{
    public sealed class UltimateAfkPlugin : Plugin<Config>
    {
        private AfkTracker _tracker;

        public static UltimateAfkPlugin Instance { get; private set; }

        public override string Name
        {
            get { return "UltimateAFK"; }
        }

        public override string Description
        {
            get { return "Modern LabAPI 1.1.7 rewrite of Ultimate-AFK with movement, rotation, interaction, and SCP-079 tracking, grace countdown hints, Spectator replacement, and custom role support."; }
        }

        public override string Author
        {
            get { return "NotBrendan"; }
        }

        public override Version Version
        {
            get { return new Version(1, 0, 2); }
        }

        public override Version RequiredApiVersion
        {
            get { return new Version(1, 1, 7); }
        }

        public override void Enable()
        {
            Instance = this;
            if (Config == null)
                Config = new Config();

            if (!Config.IsEnabled)
            {
                Logger.Info("[UltimateAFK] Plugin is disabled in config (is_enabled: false).");
                return;
            }

            _tracker = new AfkTracker(this);
            _tracker.RegisterEvents();

            Logger.Info(string.Format(
                "[UltimateAFK] Enabled v{0} (afk_time={1}s, grace_time={2}s, num_before_kick={3}, try_replace={4}, ignore_remote_admin={5}).",
                Version,
                Config.AfkTime,
                Config.GraceTime,
                Config.NumBeforeKick,
                Config.TryReplace,
                Config.IgnoreRemoteAdmin));
        }

        public override void Disable()
        {
            if (_tracker != null)
            {
                _tracker.UnregisterEvents();
                _tracker = null;
            }
            Instance = null;
            Logger.Info("[UltimateAFK] Disabled.");
        }
    }
}
