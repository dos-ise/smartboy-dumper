using System.IO;

namespace CoreBoy.memory.cart.battery
{
    // Liest/schreibt das rohe SRAM-Format (<rom>.sav), wie es der
    // Smartboy-Dumper erzeugt. CoreBoys ursprüngliche FileBattery nutzte
    // ein JSON-Format und den Dateinamen relativ zum Arbeitsverzeichnis.
    public class RawBattery : IBattery
    {
        private readonly FileInfo _saveFile;

        public RawBattery(string romFullPath)
        {
            _saveFile = new FileInfo(Path.ChangeExtension(romFullPath, ".sav"));
        }

        public void LoadRam(int[] ram)
        {
            if (!_saveFile.Exists)
            {
                return;
            }

            var bytes = File.ReadAllBytes(_saveFile.FullName);
            var n = System.Math.Min(ram.Length, bytes.Length);
            for (var i = 0; i < n; i++)
            {
                ram[i] = bytes[i];
            }
        }

        public void SaveRam(int[] ram)
        {
            var bytes = new byte[ram.Length];
            for (var i = 0; i < ram.Length; i++)
            {
                bytes[i] = (byte)(ram[i] & 0xff);
            }

            File.WriteAllBytes(_saveFile.FullName, bytes);
        }

        public void LoadRamWithClock(int[] ram, long[] clockData)
        {
            LoadRam(ram);
        }

        public void SaveRamWithClock(int[] ram, long[] clockData)
        {
            SaveRam(ram);
        }
    }
}
