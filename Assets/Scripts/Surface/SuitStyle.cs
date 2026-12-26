using System;
using System.IO;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // A value type on purpose: a fitting, a preset, and each network pose are
    // independent copies. No per-pose arrays or shared mutable preview colours.
    internal struct SuitStyle
    {
        internal const int Presets=6, ColourCount=20, ZoneCount=20;
        internal const int MinBytes=4, Bytes=MinBytes+3*ZoneCount;
        private static readonly int[] FirstItem={0,8,13,17,22};
        private static readonly int[] Start={0,5,11,16,20};
        private static readonly int[] Shift={0,3,6,8};
        private static readonly uint[] Mask={7,7,3,7};
        internal static int First(int slot) => FirstItem[slot];
        internal static int Count(int slot) => FirstItem[slot+1]-FirstItem[slot];

        internal static readonly string[] Names={
            "Пилот","Стриж","Росток","Лисандер","Орбита","Луч","Скат","Рысь",
            "Стриж","Росток","Вектор","Глубина","Полюс",
            "Стриж","Росток","Вектор","Полюс",
            "Росток","Вектор","Глубина","Связь","Без ранца"};
        internal static readonly int[] Cost={
            0,250,300,450,0,0,0,0,
            0,550,0,0,0,
            0,200,0,0,
            0,0,0,0,0};
        internal static readonly string[][] Zones={
            new[]{"Корпус","Полоса","Вставки","Забрало","Фонарь"},
            new[]{"Корпус","Полоса","Уплотнитель","Забрало"},
            new[]{"Корпус","Ободок","Индикатор","Забрало"},
            new[]{"Корпус","Антенны","Вставки","Забрало"},
            new[]{"Корпус","Ободок","Вставки","Забрало","Фонарь"},
            new[]{"Корпус","Полоса","Вставки","Забрало","Фонарь"},
            new[]{"Корпус","Полоса","Вставки","Забрало","Фонарь"},
            new[]{"Корпус","Антенны","Вставки","Забрало","Фонарь"},
            new[]{"Ткань","Отделка","Вставки","Металл","Перчатки"},
            new[]{"Ткань","Пластины","Вставки","Акценты","Перчатки","Подсумки"},
            new[]{"Ткань","Отделка","Вставки","Металл","Перчатки","Свет и пояс"},
            new[]{"Ткань","Отделка","Вставки","Металл","Перчатки","Свет и ремни"},
            new[]{"Ткань","Отделка","Вставки","Металл","Перчатки","Свет и сумки"},
            new[]{"Основа","Полоса","Подошва","Рант"},
            new[]{"Основа","Носки","Подошва","Застёжки","Манжеты"},
            new[]{"Основа","Носки","Подошва","Застёжки","Манжеты"},
            new[]{"Основа","Носки","Подошва","Застёжки","Манжеты"},
            new[]{"Корпус","Отделка","Металл","Свечение"},
            new[]{"Корпус","Отделка","Металл","Свечение"},
            new[]{"Корпус","Отделка","Металл","Свечение"},
            new[]{"Корпус","Отделка","Металл","Свечение"},
            Array.Empty<string>()};
        private static readonly uint[][] Factory={
            new uint[]{0xffe2c9,0xff5c0b,0x00666a,0x11191d,0xffbc12},
            new uint[]{0xffe1c2,0xff6621,0x077c82,0x132534},
            new uint[]{0x95c967,0xffe5ce,0xffaf17,0x18272c},
            new uint[]{0xf9dec2,0xff711b,0x803655,0x2c1739},
            new uint[]{0xfff0d8,0xd47138,0x275773,0x0c2236,0x5deafe},
            new uint[]{0xf5b324,0xffefdc,0x3d3451,0x191b2d,0xff7354},
            new uint[]{0x174660,0x4bdac1,0xe9dbc6,0x0e1625,0x4affed},
            new uint[]{0xcc6149,0xffc583,0x632d50,0x26182e,0xffce4f},
            new uint[]{0xff560b,0xffe3c8,0x006970,0x998077,0xffe3c8},
            new uint[]{0xffe7cc,0xb3d948,0x68764c,0xff7d03,0xb3d948,0x686722},
            new uint[]{0x38475b,0xffad38,0x122433,0xa0b3bb,0xffe6cf,0xeb5c2b},
            new uint[]{0x164060,0x40dfc9,0x142039,0x8eaeaf,0xc0e5da,0x218690},
            new uint[]{0xfff2db,0x619bb9,0x27385a,0x9a9696,0xf7e9d1,0xe58157},
            new uint[]{0xffe2c7,0xff570b,0xff6507,0x735646},
            new uint[]{0xffe6ce,0x828037,0xff750d,0xff7900,0x74805a},
            new uint[]{0x38475b,0xffaf38,0x172533,0xd27a3e,0xffe6cf},
            new uint[]{0xffebd2,0x6999b9,0x2a395a,0xdd7150,0xc4dce2},
            new uint[]{0xffe4ca,0x006970,0x998077,0xb3ed0e},
            new uint[]{0x38475b,0xffad38,0x9fafbd,0xff7238},
            new uint[]{0x16374f,0x2ab6a9,0x8eaeaf,0x53fff5},
            new uint[]{0xffe8c9,0xe65b36,0x596974,0xffc937},
            Array.Empty<uint>()};
        private static readonly uint[] Palette={0,0xfff2dc,0xffd247,0xff791e,0xee4541,0xff79a8,0xb791ff,0x568cff,0x30caca,0x90d75c,0x60707e,
            0xc39569,0xc77c0e,0xc24710,0x952d46,0x954c77,0x573988,0x214c85,0x106969,0x34613e,0x1a202b};

        // Low 12 bits select four cuts (3+3+2+3) and body. Upper 20
        // distinguish factory colours from overrides, including pure black.
        private uint header;
        private ulong ownerTag; // Local fitting only, never part of a network packet.
        private struct Dyes
        {
            private uint a,b,c,d,e;
            internal uint this[int i]
            {
                get => i switch {0=>a,1=>b,2=>c,3=>d,_=>e};
                set { switch(i) {case 0:a=value;break; case 1:b=value;break; case 2:c=value;break; case 3:d=value;break; default:e=value;break;} }
            }
            internal bool Same(in Dyes other) => a==other.a && b==other.b && c==other.c && d==other.d && e==other.e;
        }
        private Dyes a,b,c,d;
        private static ref Dyes Group(ref SuitStyle s,int index)
        {
            if (index<5) return ref s.a;
            if (index<10) return ref s.b;
            if (index<15) return ref s.c;
            return ref s.d;
        }
        private static uint Flag(int i) => 1u<<(i+12);
        internal bool Male => (header&2048)!=0;
        internal int Item(int slot) => First(slot)+(int)((header>>Shift[slot])&Mask[slot]);
        internal void ToggleBody() => header^=2048;
        internal bool Same(in SuitStyle other) => header==other.header &&
            (header<4096 || a.Same(other.a) && b.Same(other.b) && c.Same(other.c) && d.Same(other.d));
        internal void Choose(int slot,int id)
        {
            if ((uint)slot>=4 || (uint)(id-First(slot))>=Count(slot) || Item(slot)==id) return;
            header=(header&~(Mask[slot]<<Shift[slot]))|((uint)(id-First(slot))<<Shift[slot]);
            for (int i=Start[slot];i<Start[slot+1];i++) Paint(i,0,false);
        }
        private void Paint(int i,uint colour,bool custom)
        {
            header=custom ? header|Flag(i) : header&~Flag(i);
            Group(ref this,i)[i%5]=colour;
        }
        internal void Tint(int slot,int zone,int index)
        {
            if ((uint)index>ColourCount || (uint)slot>=4 || (uint)zone>=Zones[Item(slot)].Length) return;
            Paint(Start[slot]+zone,Palette[index],index!=0);
        }
        internal void Tint(int slot,int zone,Color colour)
        {
            Color32 c=colour;
            TintRgb(slot,zone,(uint)((c.r<<16)|(c.g<<8)|c.b));
        }
        internal void TintRgb(int slot,int zone,uint rgb)
        {
            if ((uint)slot>=4 || (uint)zone>=Zones[Item(slot)].Length || rgb>0xffffff) return;
            Paint(Start[slot]+zone,rgb,true);
        }
        internal uint Rgb(int slot,int zone)
        {
            if ((uint)slot>=4 || (uint)zone>=Zones[Item(slot)].Length) return 0;
            int i=Start[slot]+zone;
            return (header&Flag(i))==0 ? Factory[Item(slot)][zone] : Group(ref this,i)[i%5];
        }
        internal byte Swatch(int slot,int zone)
        {
            if ((uint)slot>=4 || (uint)zone>=Zones[Item(slot)].Length || (header&Flag(Start[slot]+zone))==0) return 0;
            uint rgb=Rgb(slot,zone);
            for (byte i=1;i<Palette.Length;i++) if (Palette[i]==rgb) return i;
            return 255;
        }
        private static Color ToColour(uint rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        internal Color Colour(int slot,int zone) => ToColour(Rgb(slot,zone));
        internal Color Colour(int slot,int zone,int index)
        {
            if (index>0 && index<Palette.Length) return ToColour(Palette[index]);
            if (index==0 && (uint)slot<4 && (uint)zone<Factory[Item(slot)].Length) return ToColour(Factory[Item(slot)][zone]);
            return Colour(slot,zone);
        }
        internal void Fill(Color[] colours)
        {
            for (int slot=0;slot<4;slot++)
                for (int i=Start[slot];i<Start[slot+1];i++)
                    colours[i]=Colour(slot,i-Start[slot]).linear;
        }

        // 4 bytes stock, 3 bytes per repainted zone. Even a fully customised
        // eight-person snapshot fits in one Steam datagram.
        internal void Write(BinaryWriter w)
        {
            w.Write(header);
            for (int i=0;i<ZoneCount;i++)
            {
                if ((header&Flag(i))==0) continue;
                uint rgb=Group(ref this,i)[i%5];
                w.Write((byte)(rgb>>16)); w.Write((byte)(rgb>>8)); w.Write((byte)rgb);
            }
        }
        internal static SuitStyle Read(BinaryReader r)
        {
            var s=new SuitStyle{header=r.ReadUInt32()};
            for (int slot=0;slot<4;slot++)
            {
                int id=s.Item(slot);
                if (id>=First(slot+1)) throw new InvalidDataException();
                int end=Start[slot]+Zones[id].Length;
                for (int i=Start[slot];i<Start[slot+1];i++)
                {
                    if ((s.header&Flag(i))==0) continue;
                    if (i>=end) throw new InvalidDataException();
                    Group(ref s,i)[i%5]=(uint)((r.ReadByte()<<16)|(r.ReadByte()<<8)|r.ReadByte());
                }
            }
            return s;
        }

        private const string Key="Expedition.Suit.";
        private static Profile active;
        private static bool awaitingIdentity;
        internal static ulong ProfileId { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetProfile() => UseProfile(0);
        internal static void UseProfile(ulong account,bool awaitingSteam=false)
        {
            active=null;
            ProfileId=account;
            awaitingIdentity=awaitingSteam;
        }
        // An editor capture or a temporary ID of zero while Steam signs in
        // must not claim the old shared profile before the first player.
        private static Profile Local => active??=new Profile(Key,ProfileId,
            !awaitingIdentity && Application.isPlaying && !Application.isBatchMode);
        internal static SuitStyle Current => Local.Load(0);
        internal static int Owned => Local.Owned;
        internal static int Balance => Local.Balance;
        internal int Price => Local.Price(this);
        internal static bool Saved(int slot) => Local.Saved(slot);
        internal static SuitStyle Load(int slot) => Local.Load(slot);
        internal bool Save(int slot) => Local.Save(slot,this);
        private int Items => (1<<Item(0))|(1<<Item(1))|(1<<Item(2))|(1<<Item(3));

        // The legacy profile had one global inventory and three records. It
        // belongs to the first local account that successfully imports it.
        internal sealed class Profile
        {
            private readonly string key;
            private readonly ulong ownerTag;
            private readonly SuitStyle[] slots=new SuitStyle[Presets+1];
            private int occupied,revision;
            internal int Owned { get; private set; }
            internal int Balance => 2400-Spent(Owned);
            internal int Price(SuitStyle suit) => Spent(suit.Items&~Owned);
            private static int Spent(int mask)
            {
                int total=0;
                for (int i=0;i<Cost.Length;i++) if ((mask&(1<<i))!=0) total+=Cost[i];
                return total;
            }
            internal bool Saved(int slot) => (uint)slot<=Presets && (occupied&(1<<slot))!=0;
            internal SuitStyle Load(int slot)
            {
                var suit=Saved(slot) ? slots[slot] : default;
                suit.ownerTag=ownerTag;
                return suit;
            }
            internal Profile(string root,ulong account,bool import=true)
            {
                key=root+"v2."+account+".";
                ownerTag=account+1;
                for (int i=0;i<Cost.Length;i++) if (Cost[i]==0) Owned|=1<<i;
                Restore(PlayerPrefs.GetString(key+"0"));
                Restore(PlayerPrefs.GetString(key+"1"));
                if (revision>0 || !import) return;
                string legacy=root+"v1",claim=legacy+"Owner";
                if (PlayerPrefs.GetString(claim,account.ToString())!=account.ToString()) return;
                bool items=PlayerPrefs.HasKey(legacy+"Items");
                int old=PlayerPrefs.GetInt(legacy+"Items",0);
                for (int i=0;i<8;i++) if ((old&(1<<i))!=0) Owned|=1<<UpgradeId(i);
                for (int i=0;i<=Presets;i++)
                {
                    if (!TryLegacy(PlayerPrefs.GetString(legacy+i),out var suit)) continue;
                    occupied|=1<<i;
                    slots[i]=suit;
                    if (i==0) Owned|=suit.Items;
                }
                if (items || occupied!=0) Commit(claim);
            }

            private static int UpgradeId(int old) => old<4 ? old : old<6 ? old+4 : old+7;
            private static bool TryLegacy(string text,out SuitStyle suit)
            {
                suit=default;
                if (text.Length!=24) return false;
                byte[] b;
                try { b=Convert.FromBase64String(text); }
                catch (FormatException) { return false; }
                if (b.Length!=17 || b[0]>31) return false;
                for (int i=1;i<b.Length;i++) if (b[i]>ColourCount) return false;
                suit.Choose(0,b[0]&3);
                suit.Choose(1,UpgradeId(4+((b[0]>>2)&1)));
                suit.Choose(2,UpgradeId(6+((b[0]>>3)&1)));
                if ((b[0]&16)!=0) suit.ToggleBody();
                for (int slot=0;slot<3;slot++)
                    for (int i=0;i<Zones[suit.Item(slot)].Length;i++)
                        suit.Tint(slot,i,b[Start[slot]+i+1]);
                // Gloves used to share the suit trim. The vial moved to the pack.
                suit.Tint(1,4,b[7]);
                suit.Tint(3,3,b[10]);
                return true;
            }

            internal bool Save(int slot,SuitStyle suit)
            {
                if ((uint)slot>Presets || suit.ownerTag!=0 && suit.ownerTag!=ownerTag) return false;
                if (slot==0 && Balance<Price(suit)) return false;
                int oldOwned=Owned,oldOccupied=occupied;
                var prior=slots[slot];
                if (slot==0) Owned|=suit.Items;
                occupied|=1<<slot;
                slots[slot]=suit;
                if (Commit()) return true;
                Owned=oldOwned;
                occupied=oldOccupied;
                slots[slot]=prior;
                return false;
            }

            // Alternate two complete generations. A truncated latest write
            // cannot split the equipped outfit from the items charged for it.
            private bool Commit(string claim=null)
            {
                try
                {
                    using var stream=new MemoryStream(512);
                    using var w=new BinaryWriter(stream);
                    w.Write(revision+1);
                    w.Write(Owned);
                    w.Write((byte)occupied);
                    for (int i=0;i<slots.Length;i++) if (Saved(i)) slots[i].Write(w);
                    w.Write(Checksum(stream.GetBuffer(),(int)stream.Length));
                    string encoded=Convert.ToBase64String(stream.GetBuffer(),0,(int)stream.Length);
                    if (claim!=null) PlayerPrefs.SetString(claim,(ownerTag-1).ToString());
                    PlayerPrefs.SetString(key+((revision+1)&1),encoded);
                    PlayerPrefs.Save();
                    revision++;
                    return true;
                }
                catch (PlayerPrefsException) { return false; }
            }

            private static uint Checksum(byte[] bytes,int count)
            {
                uint sum=0;
                for (int i=0;i<count;i++) sum=unchecked(sum*31+bytes[i]);
                return sum;
            }
            private void Restore(string text)
            {
                if (text.Length==0 || text.Length>640) return;
                try
                {
                    byte[] bytes=Convert.FromBase64String(text);
                    if (bytes.Length<13 || Checksum(bytes,bytes.Length-4)!=BitConverter.ToUInt32(bytes,bytes.Length-4)) return;
                    using var reader=new BinaryReader(new MemoryStream(bytes,false));
                    int generation=reader.ReadInt32(),owned=reader.ReadInt32(),present=reader.ReadByte();
                    if (generation<=revision || generation==int.MaxValue || (owned>>Cost.Length)!=0 ||
                        present>=(1<<slots.Length)) return;
                    var incoming=new SuitStyle[slots.Length];
                    for (int i=0;i<slots.Length;i++) if ((present&(1<<i))!=0) incoming[i]=Read(reader);
                    if (reader.BaseStream.Position!=bytes.Length-4 || (present&1)!=0 && (incoming[0].Items&~owned)!=0) return;
                    incoming.CopyTo(slots,0);
                    occupied=present;
                    Owned=owned;
                    revision=generation;
                }
                catch (Exception ex) when (ex is FormatException or IOException or InvalidDataException) { }
            }
        }
    }
}
