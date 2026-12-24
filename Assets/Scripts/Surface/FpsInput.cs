using UnityEngine;
using UnityEngine.InputSystem;

namespace LittlePlanet.PlanetSystem
{
    internal readonly struct FpsInput
    {
        internal readonly Vector2 Move;
        internal readonly bool Jump, Sprint, Crouch, ToggleView;

        internal FpsInput(Keyboard keys)
        {
            Move=new Vector2((keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0),
                (keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0)).normalized;
            Jump=keys.spaceKey.wasPressedThisFrame;
            Sprint=keys.shiftKey.isPressed;
            Crouch=keys.ctrlKey.isPressed;
            ToggleView=keys.cKey.wasPressedThisFrame;
        }

        internal static float Speed(bool sprint,float crouch,float sprintFactor)
        {
            if (crouch>0) return Mathf.Lerp(1,.48f,crouch);
            return sprint ? 1.55f*sprintFactor : 1;
        }

        internal static float Stance(float current,bool crouch,float dt) =>
            Mathf.MoveTowards(current,crouch ? 1 : 0,dt*6);
    }
}
