using System;
using System.IO;

namespace CoreBoy
{
    public class GameboyOptions
    {
        public FileInfo? RomFile => string.IsNullOrWhiteSpace(Rom) ? null : new FileInfo(Rom);

        public string Rom { get; set; }
        public bool ForceDmg { get; set; }
        public bool ForceCgb { get; set; }
        public bool UseBootstrap { get; set; }
        public bool DisableBatterySaves { get; set; }
        public bool Debug { get; set; }
        public bool Headless { get; set; }
        public bool Interactive { get; set; }

        public bool ShowUi => !Headless;

        public bool IsSupportBatterySaves() => !DisableBatterySaves;

        public bool RomSpecified => !string.IsNullOrWhiteSpace(Rom);

        public GameboyOptions()
        {
        }

        public GameboyOptions(string romPath)
        {
            Rom = romPath;
            Verify();
        }

        public void Verify()
        {
            if (ForceDmg && ForceCgb)
            {
                throw new ArgumentException("force-dmg and force-cgb options can't be used together");
            }
        }
    }
}