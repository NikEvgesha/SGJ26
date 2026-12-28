using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One ushort addresses the cylindrical map. The original depth and water
    // codes are unchanged so a snapshot from an older save still opens.
    internal sealed class OrbitalMelt
    {
        private const int Width=512, Height=128, Size=Width*Height;
        private const byte Water=IceVolume.Cells+1, Green=Water+1, Tree=Green+1;
        private readonly byte[] cells=new byte[Size];
        private int count;
        private int treeIndex=-1;

        private static int Index(Vector3 floor)
        {
            Vector3 p=floor.normalized;
            float u=Mathf.Atan2(p.x,p.z)/(2*Mathf.PI)+.5f;
            int x=(int)(u*Width)%Width;
            int y=Mathf.Clamp((int)((p.y*.5f+.5f)*Height),0,Height-1);
            return y*Width+x;
        }

        private void Write(int i,byte value)
        {
            if (cells[i]==0) count++;
            if (value>cells[i]) cells[i]=value;
        }

        internal void Mark(Vector3 floor,int depth,bool water)
        {
            if (depth<1 || depth>IceVolume.Cells) throw new System.ArgumentOutOfRangeException(nameof(depth));
            Write(Index(floor),water ? Water : (byte)depth);
        }

        // Only visible, above-water roots reach here. A dry patch takes
        // precedence if it shares a coarse orbital texel with the shore.
        internal void MarkGreen(Vector3 floor,bool tree)
        {
            int i=Index(floor);
            if (tree && (treeIndex<0 || i<treeIndex))
            {
                // Keep a single focus even if the same crown covers several samples.
                if (treeIndex>=0) cells[treeIndex]=Green;
                treeIndex=i;
            }
            Write(i,i==treeIndex ? Tree : Green);
        }

        // Three bytes per occupied cell, at most 192 KiB in one Steam message.
        internal byte[] Pack()
        {
            if (count==0) return null;
            var bytes=new byte[count*3];
            int j=0;
            for (int i=0;i<Size;i++)
            {
                if (cells[i]==0) continue;
                bytes[j++]=(byte)(i & 255);
                bytes[j++]=(byte)(i>>8);
                bytes[j++]=cells[i];
            }
            return bytes;
        }

        internal static bool Valid(byte[] bytes,int start) => Validate(bytes,start,out _);

        internal static bool HasTree(byte[] bytes) => Validate(bytes,0,out bool tree) && tree;

        private static bool Validate(byte[] bytes,int start,out bool tree)
        {
            tree=false;
            if (bytes==null || (uint)start>=bytes.Length) return false;
            int length=bytes.Length-start;
            if (length>Size*3 || length%3!=0) return false;
            int previous=-1;
            for (int i=start;i<bytes.Length;i+=3)
            {
                int index=bytes[i] | bytes[i+1]<<8;
                byte value=bytes[i+2];
                if (index<=previous || value==0 || value>Tree || (value==Tree && tree)) return false;
                previous=index;
                if (value==Tree) tree=true;
            }
            return true;
        }

        internal static Texture2D Texture(byte[] bytes,out float yaw)
        {
            if (!Valid(bytes,0)) throw new System.ArgumentException("Invalid globe snapshot",nameof(bytes));
            var pixels=new Color32[Size];
            int focus=0, row=0, priority=0;
            for (int i=0;i<bytes.Length;i+=3)
            {
                int index=bytes[i] | bytes[i+1]<<8;
                int x=index%Width, y=index/Width;
                int value=bytes[i+2];
                if (value>priority) { priority=value; focus=x; row=y; }

                // R = footprint, G = depth (208 at the bed, 255 for water),
                // B = vegetation, A = distance field of the single tree beacon.
                // Leave adjacent measured texels intact at the coast. Only
                // sub-pixel patches spread out into the unmeasured background.
                bool green=value>=Green;
                int depth=Mathf.Min(IceVolume.Cells,value);
                byte level=(byte)(value==Water ? 255 : depth*208/IceVolume.Cells);
                float radius=green ? 3.1f : 1.35f+.6f*depth/IceVolume.Cells;
                int extent=green ? 4 : 2;
                for (int dy=-extent;dy<=extent;dy++)
                for (int dx=-extent;dx<=extent;dx++)
                {
                    if (y+dy<0 || y+dy>=Height) continue;
                    float distance=Mathf.Sqrt(dx*dx+dy*dy*1.6f);
                    int weight=Mathf.RoundToInt(255*Mathf.Clamp01((radius+1-distance)*.5f));
                    int j=(y+dy)*Width+(x+dx+Width)%Width;
                    if (distance>0 && (pixels[j].r==255 || weight<=pixels[j].r)) continue;
                    pixels[j]=new Color32((byte)(distance==0 ? 255 : Mathf.Min(254,weight)),level,
                        (byte)(green ? 255 : 0),0);
                }
            }

            // Draw once, after all shore samples, and wrap only in longitude.
            if (priority==Tree)
            {
                for (int dy=-5;dy<=5;dy++)
                for (int dx=-7;dx<=7;dx++)
                {
                    if (row+dy<0 || row+dy>=Height) continue;
                    int j=(row+dy)*Width+(focus+dx+Width)%Width;
                    float distance=Mathf.Sqrt(dx*dx+dy*dy*1.6f);
                    pixels[j].a=(byte)Mathf.RoundToInt(255*Mathf.Clamp01(1-distance/7));
                }
            }

            // Face the tree, then vegetation, then water or the deepest cut.
            yaw=199f-((focus+.5f)/Width-.5f)*360;
            var texture=new Texture2D(Width,Height,TextureFormat.RGBA32,false,true)
            {
                name="Orbital melt", wrapModeU=TextureWrapMode.Repeat,
                wrapModeV=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            return texture;
        }
    }
}
