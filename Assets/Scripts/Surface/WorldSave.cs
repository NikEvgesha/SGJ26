using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One local checkpoint per authored layout. Never apply old block IDs to edited terrain.
    internal sealed class WorldSave
    {
        const int Version=6; // v6 keeps the same samples but changes their radial spacing.
        // Development previews never read or overwrite a player slot.
        internal const int FlightBudget=1200;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        static bool Flag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(),name)>=0;
        internal static readonly bool FlightPreview=Flag("-flight-preview");
        internal static readonly bool TreePreview=!FlightPreview && Flag("-tree-preview");
        internal static readonly bool GardenPreview=!FlightPreview && !TreePreview && Flag("-garden-preview");
        internal static readonly bool ClimatePreview=GardenPreview || !FlightPreview && !TreePreview && Flag("-climate-preview");
#else
        internal static bool FlightPreview => false;
        internal static bool TreePreview => false;
        internal static bool ClimatePreview => false;
        internal static bool GardenPreview => false;
#endif
        internal static bool Preview => TreePreview || FlightPreview || ClimatePreview;
        internal static WorldSave ReadPreview(int duration)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (FlightPreview) return new WorldSave(CrewResearch.ForPreview(FlightBudget)){Duration=duration};
            if (TreePreview) return Read(Path.Combine(Application.dataPath,"..","FirstTree.world"));
            if (ClimatePreview) return Read(Path.Combine(Application.dataPath,"..",GardenPreview ? "Garden.world" : "Climate.world"));
#endif
            return null;
        }
        internal static string Folder=Path.Combine(Application.persistentDataPath,"Worlds");
        static string Slot => Path.Combine(Folder,PlanetLayout.Active.Revision+".world");
        internal static bool Exists => !Preview && (File.Exists(Slot) || File.Exists(Slot+".bak"));

        internal int Shift, Duration;
        internal PlanetProgress Progress;
        internal readonly CrewResearch Lab;
        internal byte[] Ice, Globe;
        internal bool LegacyDepth;

        internal WorldSave(CrewResearch lab=null) => Lab=lab ?? new CrewResearch();

        internal static void Store(ExpeditionLink link,byte[] ice)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (link.Lab.Tuning.Active) return;
#endif
            if (Preview || !link.Leader || link.Target is not (Stage.Hub or Stage.End)) return;
            Directory.CreateDirectory(Folder);
            string file=Slot, temp=file+".tmp";
            using (var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
            using (var w=new BinaryWriter(stream))
            {
                w.Write(Version);
                w.Write(PlanetLayout.Active.Revision);
                w.Write(link.Shift);
                w.Write(link.Duration);
                link.Progress.Write(w);
                link.Lab.Write(w,false);
                WriteBytes(w,link.GlobeMap);
                WriteBytes(w,ice);
                w.Flush();
                stream.Flush(true);
            }
            if (File.Exists(file)) File.Replace(temp,file,file+".bak");
            else File.Move(temp,file);
        }

        static void WriteBytes(BinaryWriter w,byte[] bytes)
        {
            w.Write(bytes?.Length ?? 0);
            if (bytes==null) return;
            w.Write(Hash128.Compute(bytes).ToString());
            w.Write(bytes);
        }

        static byte[] ReadBytes(BinaryReader r,int limit)
        {
            int length=r.ReadInt32();
            if (length==0) return null;
            if (length<0 || length>limit || length>r.BaseStream.Length-r.BaseStream.Position)
                throw new InvalidDataException();
            string hash=r.ReadString();
            byte[] data=r.ReadBytes(length);
            if (data.Length!=length || Hash128.Compute(data).ToString()!=hash)
                throw new InvalidDataException();
            return data;
        }

        internal static WorldSave Load(out bool recovered)
        {
            recovered=false;
            if (Preview) return null;
            string path=Slot;
            var saved=Read(path);
            if (saved!=null) return saved;
            saved=Read(path+".bak");
            recovered=saved!=null;
            return saved;
        }

        static WorldSave Read(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                using var r=new BinaryReader(File.OpenRead(path));
                int version=r.ReadInt32();
                if (version<1 || version>Version || r.ReadString()!=PlanetLayout.Active.Revision)
                    throw new InvalidDataException();
                var save=new WorldSave { LegacyDepth=version<6, Shift=r.ReadInt32(), Duration=r.ReadInt32() };
                if (save.Shift<0 || save.Shift==int.MaxValue || save.Duration<1 || save.Duration>86400 ||
                    !PlanetProgress.Read(r,out save.Progress,version<5) ||
                    !save.Lab.Read(r,false,legacy:version==1,preShip:version<4,preClimate:version<5))
                    throw new InvalidDataException();
                save.Globe=ReadBytes(r,192*1024);
                save.Ice=ReadBytes(r,512*1024*1024);
                if ((save.Globe!=null && !OrbitalMelt.Valid(save.Globe,0)) ||
                    (save.Ice==null ? save.Shift>0 : save.Ice.Length<16) ||
                    r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException();
                // Expedition.SaveIce begins with the terrain and mountain
                // seeds and a double containing total removed cubic metres.
                double removed=save.Ice==null ? 0 : BitConverter.ToDouble(save.Ice,2*sizeof(int));
                if (!(removed>=0 && removed<float.MaxValue)) throw new InvalidDataException();
                if (version==1) save.Lab.RestoreVolume((float)removed);
                else if (save.Lab.TotalMelted!=(float)removed) throw new InvalidDataException();
                return save;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or UnauthorizedAccessException or ArgumentException)
            {
                PlayLog.Event("save read failed "+ex.GetType().Name);
                Debug.LogWarning($"Не удалось прочитать мир {path}. {ex.Message}");
                return null;
            }
        }
    }
}
