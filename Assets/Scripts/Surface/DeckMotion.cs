using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Body-space channels sampled on the user's Mixamo rigs at 30 fps, in
    // metres/degrees. No source skeleton or skin is required by the player.
    internal static class DeckMotion
    {
        // Jump frames 4–17, the planted anticipation only. Hip descent,
        // forward lean and shoulder roll, retimed to settle onto a cushion.
        private static readonly Vector3[] lower={
            new(0.000f,0.000f,0.000f),new(0.001f,1.447f,-0.439f),new(0.007f,3.343f,-0.765f),
            new(0.023f,5.817f,-0.768f),new(0.055f,8.956f,-0.189f),new(0.109f,12.752f,1.249f),
            new(0.189f,17.083f,3.708f),new(0.297f,21.741f,7.031f),new(0.427f,26.493f,10.557f),
            new(0.570f,31.132f,13.230f),new(0.711f,35.361f,14.250f),new(0.839f,38.692f,13.718f),
            new(0.942f,40.570f,12.395f),new(1.000f,40.474f,10.669f)
        };
        // Breathing Idle, sampled every tenth frame: torso pitch, sway and roll.
        private static readonly Vector3[] idle={
            new(0.248f,1.216f,2.278f),new(0.449f,0.715f,3.003f),new(0.531f,0.038f,3.014f),
            new(-0.120f,-0.276f,2.835f),new(-0.772f,-0.187f,2.331f),new(-0.673f,0.402f,1.720f),
            new(-0.541f,0.943f,1.090f),new(-0.654f,1.906f,0.674f),new(-1.727f,1.955f,-0.963f),
            new(-1.353f,1.289f,-3.043f),new(-0.078f,1.040f,-3.096f),new(0.281f,1.659f,-1.888f),
            new(0.135f,1.497f,-0.970f),new(0.152f,2.079f,0.753f),new(-0.353f,1.632f,1.647f),
            new(-0.739f,1.464f,2.863f),new(0.258f,0.520f,3.684f),new(1.127f,-0.735f,3.467f),
            new(0.702f,-1.042f,1.737f),new(0.133f,-1.092f,-0.209f),new(-0.574f,-1.261f,-2.165f),
            new(-0.554f,-0.119f,-2.435f),new(-0.226f,-0.713f,-3.386f),new(0.186f,-0.465f,-2.713f),
            new(1.509f,0.100f,-2.139f),new(1.645f,0.089f,-1.807f),new(0.536f,0.936f,-0.754f),
            new(-0.645f,1.903f,0.284f),new(-1.358f,1.261f,0.009f),new(-0.543f,0.875f,0.974f)
        };
        // Walking, every other frame: hip travel, shoulder tilt and foot separation.
        private static readonly Vector3[] walk={
            new(0.004f,-0.021f,0.131f),new(-0.003f,1.849f,0.057f),new(0.009f,2.707f,0.024f),
            new(0.029f,3.926f,0.029f),new(0.056f,5.715f,-0.033f),new(0.065f,6.118f,-0.106f),
            new(0.051f,6.686f,-0.142f),new(0.016f,4.826f,-0.142f),new(-0.007f,2.423f,-0.093f),
            new(-0.003f,0.189f,-0.036f),new(0.019f,-1.274f,-0.024f),new(0.049f,-2.313f,-0.010f),
            new(0.069f,-2.556f,0.048f),new(0.063f,-3.007f,0.148f),new(0.037f,-2.861f,0.190f),
            new(0.012f,-1.184f,0.159f)
        };

        private static Vector3 Loop(Vector3[] data,float phase)
        {
            float t=Mathf.Repeat(phase,1)*data.Length;
            int i=(int)t;
            return Vector3.Lerp(data[i%data.Length],data[(i+1)%data.Length],t-i);
        }

        internal static Vector3 Breathe(float time) => Loop(idle,time/10);
        internal static Vector3 Step(float phase) => Loop(walk,phase);
        internal static Vector3 Lower(float progress)
        {
            float t=Mathf.Clamp01(progress)*(lower.Length-1);
            int i=Mathf.Min((int)t,lower.Length-2);
            return Vector3.Lerp(lower[i],lower[i+1],t-i);
        }
    }
}
