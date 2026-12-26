using System;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Camera offsets are local only. Interaction, heating and replication all use the real eye.
    internal sealed class PlayerView : IDisposable
    {
        private readonly Transform parent;
        private readonly Camera camera;
        private readonly bool station;
        private SurfaceGear suit;

        internal PlayerView(Transform parent,Camera camera,bool station)
        {
            this.parent=parent;
            this.camera=camera;
            this.station=station;
        }

        internal bool Place(bool thirdPerson,Vector3 eye,SurfacePose pose,Vector3 target)
        {
            var origin=parent.TransformPoint(eye);
            var rotation=parent.rotation*Quaternion.LookRotation(pose.look,pose.up);
            if (thirdPerson)
            {
                float scale=station ? StationView.SuitScale : 1;
                Vector3 offset=rotation*new Vector3(.72f,.41f,-1.7f)*scale;
                float distance=offset.magnitude;
                int mask=1<<parent.gameObject.layer;
                if (!station) mask|=IceVolume.Mask;
                if (Physics.SphereCast(origin,.09f*scale,offset.normalized,out var wall,distance,mask,QueryTriggerInteraction.Ignore))
                    distance=wall.distance-.03f*scale;

                // In tight tunnels avoid putting the camera inside the helmet.
                if (distance>.54f*scale && (target-origin).sqrMagnitude>.55f*.55f)
                {
                    var position=origin+offset.normalized*distance;
                    camera.transform.SetPositionAndRotation(position,
                        Quaternion.LookRotation(target-position,rotation*Vector3.up));
                    suit??=new SurfaceGear(parent,false,station);
                    suit.Visible(true);
                    if (!station) suit.Equip(pose.tool,pose.watering,pose.rank);
                    suit.Place(eye,pose,target,local:true);
                    return true;
                }
            }
            Hide();
            camera.transform.SetPositionAndRotation(origin,rotation);
            return false;
        }

        internal void Hide() => suit?.Visible(false);
        public void Dispose() => suit?.Dispose();
    }
}
