using System.Globalization;
using LittlePlanet.UI;
using TMPro;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private static string Number(float value,string format="0.##") =>
            value.ToString(format,CultureInfo.InvariantCulture).Replace('.',',');

        private readonly TMP_Text[] readings=new TMP_Text[4];
        private void ShowProgress(PlanetProgress progress)
        {
            var screen=readings[0]==null ? view.ProgressScreen() : null;
            if (screen!=null)
            {
                Paint(screen,new Color(.023f,.067f,.118f));
                Symbol(screen,EclipseGlyph.Shape.Star,-358,200,76,76,Gold);
                var title=Caption(screen,"СОСТОЯНИЕ ПЛАНЕТЫ",40,200,678,34,Gold,TextAlignmentOptions.Left);
                title.characterSpacing=5;
                Paint(Box(screen,"Header",0,149,766,3),new Color(.42f,.75f,.91f,.65f));
            }

            float percent=progress.Melted*100;
            string melt=percent>0 && percent<.0001f ? "<0,0001" : Number(percent,"0.####");
            // Avoid rounding up to the water milestone while the scanner is still locked.
            if (progress.Melted<IceOcean.UnlockFraction && melt==Number(IceOcean.UnlockFraction*100,"0.####")) melt="<"+melt;
            Row(0,EclipseGlyph.Shape.Snowflake,"Растоплено льда",melt+" %",new Color(.39f,.88f,1));
            Row(1,EclipseGlyph.Shape.Thermometer,"Средняя температура",Number(progress.TemperatureC,"0.0")+" °C",Gold);
            Row(2,EclipseGlyph.Shape.Wind,"Атмосфера",Number(progress.Atmosphere)+" %",new Color(.69f,.75f,1));
            Row(3,EclipseGlyph.Shape.Sprout,"Биомасса",Number(progress.BiomassKg)+" кг",new Color(.55f,.94f,.7f));

            void Row(int index,EclipseGlyph.Shape icon,string label,string value,Color tint)
            {
                if (readings[index]!=null) { readings[index].text=value; return; }
                float y=100-index*96;
                Symbol(screen,icon,-356,y,70,70,tint);
                Caption(screen,label,-56,y,500,33,Color.white,TextAlignmentOptions.Left);
                var reading=Caption(screen,value,222,y,306,44,tint,TextAlignmentOptions.Right);
                readings[index]=reading;
                reading.fontSizeMin=28;
                reading.fontSizeMax=44;
                reading.enableAutoSizing=true;
                if (index<3) Paint(Box(screen,"Separator",0,y-48,766,3),new Color(.35f,.7f,.9f,.19f));
            }
        }
    }
}
