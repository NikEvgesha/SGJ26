using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        private static readonly string[] Looks={"Пилот","Маяк","Биолог","Рассвет","Полюс","Форсаж","Глубина","Рысь"};
        private static readonly (int suit,int boots,int pack)[] Combinations={
            (8,13,17),(10,15,20),(9,14,17),(8,13,20),(12,16,20),(10,15,18),(11,15,19),(12,16,18)};

        // Collections preserve the player's silhouette. The personal slots also store the body.
        private static SuitStyle Collection(int i,bool male)
        {
            var look=default(SuitStyle);
            if (male) look.ToggleBody();
            var set=Combinations[i];
            look.Choose(0,i);
            look.Choose(1,set.suit);
            look.Choose(2,set.boots);
            look.Choose(3,set.pack);
            switch (i)
            {
                case 1:
                    look.TintRgb(1,0,0xbc3439);
                    look.TintRgb(1,1,0xffebcb);
                    look.TintRgb(0,1,0xd53832);
                    look.TintRgb(2,1,0xf35a38);
                    break;
                case 3:
                    look.TintRgb(1,0,0x993568);
                    look.TintRgb(1,2,0x4d2454);
                    look.TintRgb(2,1,0x993568);
                    look.TintRgb(3,1,0x993568);
                    break;
                case 4:
                    look.TintRgb(0,1,0x629bc0);
                    look.TintRgb(3,1,0x629bc0);
                    break;
                case 5:
                    look.TintRgb(1,0,0xf6ac19);
                    look.TintRgb(1,1,0x392f51);
                    look.TintRgb(2,0,0x392f51);
                    break;
                case 6:
                    look.TintRgb(2,0,0x164060);
                    look.TintRgb(2,1,0x40dfc9);
                    look.TintRgb(2,3,0x218690);
                    break;
                case 7:
                    look.TintRgb(1,0,0x623457);
                    look.TintRgb(1,1,0xf27658);
                    look.TintRgb(1,2,0x381f39);
                    look.TintRgb(2,0,0x623457);
                    look.TintRgb(2,1,0xff9959);
                    look.TintRgb(3,0,0x622d4f);
                    break;
            }
            return look;
        }

        private void Lookbook()
        {
            Label("Выберите комплект для примерки",1167,198,730,19,Ice);
            for (int i=0;i<Looks.Length;i++)
            {
                var look=Collection(i,preview.Male);
                float x=882+i%4*190,y=358+i/4*278;
                bool selected=preview.Same(look);
                Tile(Looks[i],x,y,178,264,()=>{ facing=151; TryLook(look); },selected);
                Picture(photos.Photo(40+i,look),x,y-13,109,224);
                Label(Looks[i],x,y+106,168,19,selected?Lagoon:Color.white);
                if (look.Price>0) Label(look.Price.ToString(),x+60,y-111,48,16,Gold);
            }
        }

        private void SaveLook(int slot)
        {
            if (fittingAccount!=SuitStyle.ProfileId) { CloseWardrobe(); return; }
            if (SuitStyle.Saved(slot) && overwrite!=slot)
            {
                overwrite=slot;
                RefreshWardrobe();
                return;
            }
            overwrite=0;
            bool saved=preview.Save(slot);
            RefreshWardrobe(saved ? "Образ "+slot+" сохранён" : "Не удалось сохранить образ");
        }

        private void PersonalLooks()
        {
            Label("Сохраните примерку в свободный слот. Жетоны при этом не списываются.",1167,198,760,17,Ice);
            for (int i=0;i<SuitStyle.Presets;i++)
            {
                int slot=i+1;
                float x=913+i%3*254,y=358+i/3*278;
                bool saved=SuitStyle.Saved(slot);
                var look=SuitStyle.Load(slot);
                Tile("Образ "+slot,x,y,238,264,saved?()=>{facing=151; TryLook(look);}:null,saved && preview.Same(look));
                Label("0"+slot,x-89,y-107,42,17,Ice);
                if (saved)
                {
                    Picture(photos.Photo(50+slot,look),x,y-30,93,192);
                    if (look.Price>0) Label(look.Price.ToString(),x+86,y-107,54,16,Gold);
                    if (overwrite==slot)
                    {
                        Label("Заменить образ?",x,y+64,210,17,Gold);
                        TabButton("Да",x-54,y+102,98,40,()=>SaveLook(slot),false,true);
                        TabButton("Нет",x+54,y+102,98,40,()=>{overwrite=0;RefreshWardrobe();},true);
                    }
                    else
                    {
                        TabButton("Выбрать",x-54,y+98,98,44,()=>{facing=151;TryLook(look);},true,false,17);
                        TabButton("Заменить",x+54,y+98,98,44,()=>SaveLook(slot),false,true,17);
                    }
                }
                else
                {
                    Label("Свободно",x,y-26,210,19,Ice);
                    TabButton("Сохранить",x,y+82,208,46,()=>SaveLook(slot),true);
                }
            }
        }

        private readonly List<(ulong id,string name,SuitStyle style)> roster=new();
        private float nextRoster;

        private bool RosterChanged()
        {
            nextRoster=Time.unscaledTime+.4f;
            int i=1;
            foreach (ulong id in crew.Players)
            {
                if (id==link.LocalPeerId) continue;
                if (i>=roster.Count || roster[i].id!=id || !crew.TryStyle(id,out var style) ||
                    !roster[i].style.Same(style) || roster[i].name!=steam.GetPersonaName(id)) return true;
                i++;
            }
            return i!=roster.Count;
        }

        // Prefer a noticeably different main cloth, then reward a distinct helmet.
        // Only use owned parts and never silently change a player's public outfit.
        private void SuggestLook()
        {
            var best=preview;
            float score=-1;
            for (int i=0;i<Looks.Length;i++)
            {
                var sample=Collection(i,preview.Male);
                if (sample.Price!=0) continue;
                for (int swatch=0;swatch<=SuitStyle.ColourCount;swatch++)
                {
                    var candidate=sample;
                    if (swatch!=0)
                    {
                        candidate.Tint(1,0,swatch);
                        candidate.Tint(0,1,swatch);
                        candidate.Tint(2,1,swatch);
                        candidate.Tint(3,0,swatch);
                    }
                    if (candidate.Same(preview)) continue;
                    float nearest=float.MaxValue;
                    foreach (var member in roster)
                    {
                        Color delta=candidate.Colour(1,0)-member.style.Colour(1,0);
                        float distance=delta.r*delta.r+delta.g*delta.g+delta.b*delta.b;
                        if (candidate.Item(0)!=member.style.Item(0)) distance+=.13f;
                        nearest=Mathf.Min(nearest,distance);
                    }
                    float rank=nearest+(swatch==0 ? .12f : 0);
                    if (rank<=score) continue;
                    score=rank;
                    best=candidate;
                }
            }
            sheet=1;
            facing=151;
            TryLook(best);
        }

        private void CrewGallery()
        {
            roster.Clear();
            // This page always shows the public appearance, including for the local pilot.
            roster.Add((link.LocalPeerId,"Вы",SuitStyle.Current));
            foreach (ulong id in crew.Players)
                if (id!=link.LocalPeerId && crew.TryStyle(id,out var style))
                    roster.Add((id,steam.GetPersonaName(id),style));
            nextRoster=Time.unscaledTime+.4f;
            PanelFill(Place("Ready room",800,450,1550,850),Tray,true);
            Label("ОТРЯД",230,104,338,36,Color.white,TextAlignmentOptions.Left).fontStyle=FontStyles.Bold;
            Label(roster.Count+" / "+PlanetSteamSession.PlayerLimit,286,104,110,25,Lagoon);
            DrawSheets();
            Label("Сейчас в лобби",280,148,438,19,Ice,TextAlignmentOptions.Left);
            float spacing=Mathf.Min(268,1496f/roster.Count);
            float width=spacing-12;
            for (int i=0;i<roster.Count;i++)
            {
                var member=roster[i];
                var look=member.style;
                float x=800+(i-(roster.Count-1)*.5f)*spacing;
                Tile("Участник",x,465,width,528,null,i==0);
                string name=member.name ?? "Пилот "+(i+1).ToString("00");
                Label(name.Replace('\n',' ').Replace('\r',' '),x,237,width-14,21,i==0?Lagoon:Color.white);
                float size=Mathf.Min(194,width+2);
                var paint=look.Colour(1,0);
                PanelFill(Place("Stripe",x,269,width*.58f,5),paint);
                Picture(photos.Photo(60+i,look,-1,turned),x,458,size,size*560/272);
                var kit=Label(SuitStyle.Names[look.Item(0)]+" / "+SuitStyle.Names[look.Item(1)],x,650,width-8,16,Ice);
                kit.fontSizeMin=12;
                kit.fontSizeMax=16;
                kit.enableAutoSizing=true;
                if (i==0) Label("На вас",x,693,width-8,17,Lagoon);
                else TabButton("Примерить",x,692,width-26,42,()=>{
                    sheet=rack=0;
                    facing=151;
                    TryLook(look);
                },true,false,17);
            }
            TabButton(turned?"Вид спереди":"Вид со спины",195,803,246,54,()=>{turned=!turned;RefreshWardrobe();});
            TabButton("Подобрать мне образ",497,803,304,54,SuggestLook,true);
            Label(roster.Count==1 ? "Здесь появятся другие участники лобби" :
                "Отряд увидит новый образ после применения",
                959,803,564,19,Ice);
            TabButton("Закрыть    Tab",1405,803,246,54,CloseWardrobe,false,true);
            FrameSuit();
        }
    }
}
