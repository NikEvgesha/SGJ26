using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // One ushort addresses the entire cylindrical map. Store the deepest open
    // column per cell, with one extra level for water instead of exposed land.
    internal sealed class OrbitalMelt
    {
        private const int Width=512, Height=128, Size=Width*Height;
        private const byte Water=IceVolume.Cells+1;
        private readonly byte[] depths=new byte[Size];
        private int count;

        internal void Mark(Vector3 floor,int depth,bool water)
        {
            Vector3 p=floor.normalized;
            float u=Mathf.Atan2(p.x,p.z)/(2*Mathf.PI)+.5f;
            int x=(int)(u*Width)%Width;
            int y=Mathf.Clamp((int)((p.y*.5f+.5f)*Height),0,Height-1);
            int i=y*Width+x;
            if (depths[i]==0) count++;
            if (water || depth>depths[i]) depths[i]=water ? Water : (byte)depth;
        }

        // Three bytes per occupied cell, at most 192 KiB in one Steam message.
        internal byte[] Pack()
        {
            if (count==0) return null;
            var bytes=new byte[count*3];
            int j=0;
            for (int i=0;i<Size;i++)
            {
                if (depths[i]==0) continue;
                bytes[j++]=(byte)(i & 255);
                bytes[j++]=(byte)(i>>8);
                bytes[j++]=depths[i];
            }
            return bytes;
        }

        internal static bool Valid(byte[] bytes,int start)
        {
            int length=bytes.Length-start;
            if (length<=0 || length>Size*3 || length%3!=0) return false;
            for (int i=start+2;i<bytes.Length;i+=3)
                if (bytes[i]==0 || bytes[i]>Water) return false;
            return true;
        }

        internal static Texture2D Texture(byte[] bytes,out float yaw)
        {
            var pixels=new Color32[Size];
            int focus=0, deepest=0;
            for (int i=0;i<bytes.Length;i+=3)
            {
                int index=bytes[i] | bytes[i+1]<<8;
                int x=index%Width, y=index/Width;
                int depth=bytes[i+2];
                if (depth>deepest) { deepest=depth; focus=x; }

                // Widen sub-pixel openings slightly at station viewing distance.
                // Repeat in longitude only. The original ice volume is untouched.
                float radius=1.35f+.6f*Mathf.Min(1,depth/(float)IceVolume.Cells);
                for (int dy=-2;dy<=2;dy++)
                for (int dx=-2;dx<=2;dx++)
                {
                    if (y+dy<0 || y+dy>=Height) continue;
                    float distance=Mathf.Sqrt(dx*dx+dy*dy*1.6f);
                    int weight=Mathf.RoundToInt(255*Mathf.Clamp01((radius+1-distance)*.5f));
                    int j=(y+dy)*Width+(x+dx+Width)%Width;
                    if (weight<=pixels[j].r) continue;
                    pixels[j]=new Color32((byte)weight,(byte)Mathf.Min(255,depth*255/IceVolume.Cells),
                        (byte)(depth==IceVolume.Cells ? 255 : 0),(byte)(depth==Water ? 255 : 0));
                }
            }

            // Start the slow orbit with an opening on the sunlit, visible side.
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
