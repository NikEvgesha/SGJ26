using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private bool mixer;
        private readonly Texture2D[] gradients=new Texture2D[3];
        private readonly Color32[] stripPixels=new Color32[192];
        private readonly Slider[] colourSliders=new Slider[3];
        private readonly TMP_Text[] channelValues=new TMP_Text[3];
        private Vector3 hsv;
        private TMP_InputField hexField;
        private Image selectedDye;
        private TMP_Text hexLabel;
        private uint? pipette;
        private bool newGesture;

        private void SetSwatch(int index)
        {
            var prior=preview;
            preview.Tint(rack,zone,index);
            if (!preview.Same(prior)) Remember(prior);
            RefreshWardrobe();
        }

        private void PaintControls()
        {
            var names=SuitStyle.Zones[preview.Item(rack)];
            Label("ЦВЕТ ДЕТАЛИ",927,481,270,18,Ice,TextAlignmentOptions.Left);
            if (mixer) HexBox();
            else Label("#"+preview.Rgb(rack,zone).ToString("X6"),1140,481,128,18,Color.white);
            TabButton("Скопировать",1286,480,144,36,()=>{
                pipette=preview.Rgb(rack,zone);
                RefreshWardrobe();
            },false,false,16);
            TabButton("Вставить",1457,480,170,36,!pipette.HasValue?null:()=>{
                var prior=preview;
                preview.TintRgb(rack,zone,pipette.Value);
                if (!preview.Same(prior)) Remember(prior);
                RefreshWardrobe();
            },false,false,16);
            if (pipette.HasValue) PanelFill(Place("Stored",1397,480,21,21),Decode(pipette.Value));
            for (int i=0;i<names.Length;i++)
            {
                int j=i;
                float x=913+254*(i%3),y=530+50*(i/3);
                Tile(names[i],x,y,238,40,()=>{zone=j; RefreshWardrobe();},i==zone);
                Label(names[i],x+15,y,190,18,i==zone?Lagoon:Color.white);
                var dot=PanelFill(Place("Dye",x-93,y,24,24),preview.Colour(rack,i));
                if (i==zone) selectedDye=dot;
            }
            if (mixer) MixerControls();
            else for (int i=0;i<SuitStyle.ColourCount;i++)
            {
                int j=i+1;
                float x=824+76.25f*(i%10),y=638+54*(i/10);
                bool active=j==preview.Swatch(rack,zone);
                if (active) PanelFill(Place("Swatch outline",x,y,71,52),Color.white);
                Tile("Тон "+j,x,y,62,42,()=>SetSwatch(j),false,false,preview.Colour(rack,zone,j));
            }
            TabButton(mixer?"Палитра":"Настроить цвет",977,752,366,44,()=>{mixer=!mixer;RefreshWardrobe();},mixer);
            TabButton("Исходный цвет",1358,752,366,44,()=>SetSwatch(0));
        }

        private static Color Decode(uint rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

        private void HexBox()
        {
            var box=Place("HEX",1112,480,166,36);
            var bg=PanelFill(box,Card,true);
            hexField=box.gameObject.AddComponent<TMP_InputField>();
            hexField.targetGraphic=bg;
            hexField.navigation=new Navigation{mode=Navigation.Mode.None};
            var area=Box(box,"Value",0,0,146,36);
            area.gameObject.AddComponent<RectMask2D>();
            hexField.textViewport=area;
            hexLabel=Caption(area,"",0,0,145,18,Color.white);
            hexField.textComponent=hexLabel;
            hexField.richText=false;
            hexField.characterLimit=7;
            hexField.text="#"+preview.Rgb(rack,zone).ToString("X6");
            var field=hexField;
            field.onSelect.AddListener(_=>newGesture=true);
            field.onValueChanged.AddListener(code=>{
                if (hexField!=field) return;
                if (code.StartsWith("#")) code=code.Substring(1);
                if (code.Length!=6 || !ColorUtility.TryParseHtmlString("#"+code,out var c))
                {
                    hexLabel.color=Gold;
                    return;
                }
                hexLabel.color=Color.white;
                Color.RGBToHSV(c,out hsv.x,out hsv.y,out hsv.z);
                MixColour(false);
            });
            field.onEndEdit.AddListener(_=>{
                if (hexField!=field) return;
                field.SetTextWithoutNotify("#"+preview.Rgb(rack,zone).ToString("X6"));
                hexLabel.color=Color.white;
            });
        }

        private void MixerControls()
        {
            Color.RGBToHSV(preview.Colour(rack,zone),out hsv.x,out hsv.y,out hsv.z);
            string[] labels={"Тон","Насыщенность","Яркость"};
            for (int i=0;i<3;i++)
            {
                int channel=i;
                float y=630+i*35;
                Label(labels[i],874,y,160,17,Ice,TextAlignmentOptions.Left);
                channelValues[i]=Label("",1511,y,64,16,Color.white,TextAlignmentOptions.Right);
                gradients[i]??=new Texture2D(stripPixels.Length,1,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                var track=Place(labels[i],1204,y,506,34);
                Paint(track,Color.clear,true);
                Picture(gradients[i],1204,y,490,18);
                var lane=Box(track,"Range",0,0,490,30);
                var handle=Box(lane,"Knob",0,0,14,0);
                var graphic=PanelFill(handle,Color.white);
                PanelFill(Box(handle,"Tick",0,0,5,23),Ink);
                var trigger=track.gameObject.AddComponent<EventTrigger>();
                var start=new EventTrigger.Entry{eventID=EventTriggerType.PointerDown};
                start.callback.AddListener(_=>newGesture=true);
                trigger.triggers.Add(start);
                var slider=colourSliders[i]=track.gameObject.AddComponent<Slider>();
                slider.navigation=new Navigation{mode=Navigation.Mode.None};
                slider.handleRect=handle;
                slider.targetGraphic=graphic;
                slider.onValueChanged.AddListener(value=>{
                    hsv[channel]=value;
                    MixColour(true);
                });
                // The knob must be drawn after the colour bar.
                track.SetAsLastSibling();
            }
            RepaintMixer();
        }

        private void MixColour(bool updateHex)
        {
            var prior=preview;
            preview.Tint(rack,zone,Color.HSVToRGB(hsv.x,hsv.y,hsv.z));
            if (newGesture && !prior.Same(preview)) { Remember(prior); newGesture=false; }
            selectedDye.color=preview.Colour(rack,zone);
            fitting.Apply(preview);
            if (updateHex)
            {
                hexField.SetTextWithoutNotify("#"+preview.Rgb(rack,zone).ToString("X6"));
                hexLabel.color=Color.white;
            }
            RepaintMixer();
        }

        private void RepaintMixer()
        {
            for (int i=0;i<3;i++)
            {
                colourSliders[i].SetValueWithoutNotify(hsv[i]);
                channelValues[i].text=i==0 ? Mathf.RoundToInt(hsv.x*360)+"°" : Mathf.RoundToInt(hsv[i]*100)+"%";
                for (int j=0;j<stripPixels.Length;j++)
                {
                    float t=(float)j/(stripPixels.Length-1);
                    stripPixels[j]=i switch
                    {
                        0=>Color.HSVToRGB(t,1,1),
                        1=>Color.HSVToRGB(hsv.x,t,Mathf.Max(hsv.z,.25f)),
                        _=>Color.HSVToRGB(hsv.x,hsv.y,t)
                    };
                }
                gradients[i].SetPixels32(stripPixels);
                gradients[i].Apply(false);
            }
        }
    }
}
