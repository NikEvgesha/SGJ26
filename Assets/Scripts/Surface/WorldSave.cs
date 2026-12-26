using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One local checkpoint per authored layout. Never apply old block IDs to edited terrain.
    internal sealed class WorldSave
    {
        const int Version=2;
        internal static string Folder=Path.Combine(Application.persistentDataPath,"Worlds");
        static string Slot => Path.Combine(Folder,PlanetLayout.Active.Revision+".world");
        internal static bool Exists => File.Exists(Slot) || File.Exists(Slot+".bak");

        internal int Shift, Duration;
        internal PlanetProgress Progress;
        internal readonly CrewResearch Lab=new();
        internal byte[] Ice, Globe;

        internal static void Store(ExpeditionLink link,byte[] ice)
        {
            if (!link.Leader || link.Target is not (Stage.Hub or Stage.End)) return;
            Directory.CreateDirectory(Folder);
            string file=Slot, temp=file+".tmp";
            using (var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
            using (var w=new BinaryWriter(stream))
            {
                w.Write(Version);
                w.Write(PlanetLayout.Active.Revision);
                w.Write(link.Shift);
                w.Write(link.Duration);
                w.Write(link.Progress.Melted);
                w.Write(link.Progress.Atmosphere);
                w.Write(link.Progress.BiomassKg);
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
            string path=Slot;
            recovered=false;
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
                if (version is not (1 or Version) || r.ReadString()!=PlanetLayout.Active.Revision)
                    throw new InvalidDataException();
                var save=new WorldSave { Shift=r.ReadInt32(), Duration=r.ReadInt32() };
                float melted=r.ReadSingle(), atmosphere=r.ReadSingle(), biomass=r.ReadSingle();
                if (save.Shift<0 || save.Shift==int.MaxValue || save.Duration<1 || save.Duration>86400 ||
                    !(melted>=0 && melted<=1 && atmosphere>=0 && atmosphere<=100 &&
                    biomass>=0 && biomass<=float.MaxValue) || !save.Lab.Read(r,false,version==1))
                    throw new InvalidDataException();
                save.Progress=new PlanetProgress(melted,atmosphere,biomass);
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
