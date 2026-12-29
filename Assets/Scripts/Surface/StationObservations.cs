using UnityEngine;
using UnityEngine.InputSystem;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private enum Exhibit { None, Planet, Skeleton, Bell }
        private RectTransform observation;
        private Exhibit observing;
        private Quaternion initialGlobe;
        private byte[] observedMap;
        private TMPro.TMP_Text observationNote;
        private string PlanetNote => treeOnMap
            ? "Золотое кольцо отмечает первое дерево. Вращайте планету мышью."
            : "Двигайте мышью, чтобы повернуть планету.";
        private Vector2 orbit;

        private static Exhibit ExhibitAt(Vector3 p)
        {
            if (Mathf.Abs(p.x+2.08f)<1.65f && p.z< -6.3f) return Exhibit.Planet;
            if (Mathf.Abs(p.x+13.8f)<3.15f && Mathf.Abs(p.z-.28f)<1.46f) return Exhibit.Skeleton;
            if (Mathf.Abs(p.x-12.8f)<.94f && p.z>8.12f && p.z<12.94f) return Exhibit.Bell;
            return Exhibit.None;
        }

        private static string ExhibitHint(Exhibit exhibit) => exhibit switch
        {
            Exhibit.Planet=>"E    Рассмотреть планету",
            Exhibit.Skeleton=>"E    Рассмотреть скелет",
            Exhibit.Bell=>"E    Рассмотреть цветок",
            _=>null
        };

        private void OpenObservation()
        {
            if (observation!=null || link.Aboard || page!=null) return;
            observing=ExhibitAt(deckEye);
            if (observing==Exhibit.None) return;
            focused=false;
            playerView.Hide();
            crew.Visible(false);
            footHud.gameObject.SetActive(false);
            deckHeader.gameObject.SetActive(false);

            Vector3 eye, target;
            float fov;
            string title, note;
            if (observing==Exhibit.Planet)
            {
                initialGlobe=view.Globe.localRotation;
                observedMap=link.GlobeMap;
                orbit=Vector2.zero;
                eye=new Vector3(-1.5f,2.30f,-6.05f);
                target=transform.InverseTransformPoint(view.Globe.position);
                fov=41;
                title="Растоплено льда    "+readings[0].text;
                note=PlanetNote;
            }
            else if (observing==Exhibit.Skeleton)
            {
                eye=new Vector3(-16.8f,2.44f,2.5f);
                target=new Vector3(-14.943f,3.42f,-1.8f);
                fov=62;
                title="Подо льдом было море?";
                note="У этого пловца были пальцы. Их кости видны в ластах.";
            }
            else
            {
                // Frame the underside of the bell above the third irrigation bed.
                eye=new Vector3(15.74f,2.68f,8.924f);
                target=new Vector3(15.18f,4.15f,10.21f);
                fov=58;
                title="Живой фонарь";
                note="Загляните под лепестки. Там целая россыпь огоньков.";
            }
            var cam=view.Camera;
            cam.transform.SetPositionAndRotation(transform.TransformPoint(eye),
                transform.rotation*Quaternion.LookRotation(target-eye));
            cam.fieldOfView=Mathf.Max(fov,2*Mathf.Atan(1.66f*Mathf.Tan(fov*.5f*Mathf.Deg2Rad)/cam.aspect)*Mathf.Rad2Deg);

            observation=Box(canvas,"Observation",0,74,794,86,new Vector2(.5f,0));
            Paint(observation,new Color(.015f,.045f,.078f,.87f));
            Paint(Box(observation,"Accent",-395,0,4,86),Gold);
            Caption(observation,title,-81,16,574,21,Gold,TMPro.TextAlignmentOptions.Left);
            observationNote=Caption(observation,note,-81,-15,574,17,Color.white,TMPro.TextAlignmentOptions.Left);
            Caption(observation,"E / Esc    Назад",284,0,182,17,Ice);
        }

        private void Observe(Keyboard keys)
        {
            // A guest can reach the window before the team's latest map has arrived.
            if (observing==Exhibit.Planet && observedMap!=link.GlobeMap)
            {
                observedMap=link.GlobeMap;
                observationNote.text=PlanetNote;
                initialGlobe=view.Globe.localRotation;
            }
            if (!Application.isFocused || steam.OverlayActive)
            {
                focused=false;
                return;
            }
            if (keys!=null && (keys.eKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame))
            {
                CloseObservation();
                return;
            }
            if (observing!=Exhibit.Planet || Mouse.current==null) return;
            if (!Application.isBatchMode)
            {
                Cursor.lockState=CursorLockMode.Locked;
                Cursor.visible=false;
            }
            if (focused) orbit+=Mouse.current.delta.ReadValue()*(.18f*Expedition.Sensitivity);
            focused=true;
            orbit.y=Mathf.Clamp(orbit.y,-86,86);
            view.Globe.localRotation=Quaternion.Euler(-orbit.y,-orbit.x,0)*initialGlobe;
        }

        private void CloseObservation()
        {
            if (observing==Exhibit.Planet) view.Globe.localRotation=initialGlobe;
            observedMap=null;
            observing=Exhibit.None;
            observation.gameObject.SetActive(false);
            Destroy(observation.gameObject);
            observation=null;
            focused=false;
            if (!isActiveAndEnabled) return;
            crew.Visible(true);
            footHud.gameObject.SetActive(true);
            deckHeader.gameObject.SetActive(true);
            view.Camera.fieldOfView=Expedition.Fov;
            PlaceDeckCamera();
        }
    }
}
