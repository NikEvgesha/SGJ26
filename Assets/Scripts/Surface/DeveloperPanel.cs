#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using LittlePlanet.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LittlePlanet.PlanetSystem
{
    [DefaultExecutionOrder(-50)]
    internal sealed class DeveloperPanel : MonoBehaviour
    {
        private Expedition run;
        private ExpeditionLink link;
        private InputAction toggle;
        private RectTransform canvas,window,body;
        private TMP_Text banner,badge,status;
        private TMP_FontAsset font;
        private static bool open;
        private static int closedFrame=-1;
        internal static bool Blocked => open || Time.frameCount==closedFrame;
        private Stage stage;
        private uint visit;
        private int page,tool,seconds,tier;
        private bool water,confirm;
        private float melt,green;
        private int revision;
        private DeveloperBalance draft;
        private static readonly Color Ink=new(.035f,.072f,.111f),Card=new(.072f,.138f,.195f),
            Muted=new(.65f,.78f,.87f), Cyan=new(.37f,.92f,.97f), Gold=new(1,.79f,.50f);
        private static readonly string[] Pages={"Экипаж","Инструменты","Исследования","Планета","База"};
        private StationClub stationClub;
        private bool museumOpen,gardenOpen;

        private void Awake()
        {
            run=GetComponent<Expedition>();
            link=run.Link;
            // Track short taps even when the press and release arrive in one update.
            toggle=new InputAction("Developer panel",InputActionType.Button,"<Keyboard>/f8");
            toggle.Enable();
            open=false;
            closedFrame=-1;
        }

        private void OnDestroy()
        {
            toggle?.Dispose();
            Close();
        }

        private void Update()
        {
            var keys=Keyboard.current;
            bool available=!run.Loading && !run.InFlight && !run.Steam.OverlayActive &&
                BugReportWindow.Current==null && run.Surface!=null &&
                (link.Target==Stage.Hub || link.Target==Stage.Planet && link.Running);
            if(stage!=link.Target || visit!=link.Visit || !available)
            {
                if(open) Close();
                if(canvas!=null) Destroy(canvas.gameObject);
                canvas=window=body=null;
                badge=null;
                stage=link.Target;
                visit=link.Visit;
                if(!available) return;
            }
            bool pressed=toggle.WasPressedThisFrame();
            if(open && (!run.CanTune || pressed || keys!=null && keys.escapeKey.wasPressedThisFrame))
            {
                Close();
                return;
            }
            if(!open && pressed && run.CanTune)
            {
                if(stage==Stage.Hub)
                {
                    var station=FindFirstObjectByType<StationScene>();
                    if(station==null || !station.CanOpenDeveloperPanel) return;
                    stationClub=station.DeveloperClub;
                }
                // The inactive planet keeps its results screen until the next shift.
                else if(run.Surface.MenuOpen) return;
                if(!EnsureCanvas()) return;
                Open();
            }
            if(open)
            {
                Cursor.lockState=CursorLockMode.None;
                Cursor.visible=true;
                if(revision!=link.Lab.Revision) Refresh("Баланс обновлён экипажем");
                if(page==4 && stationClub!=null &&
                    (museumOpen!=stationClub.MuseumOpen || gardenOpen!=stationClub.GardenOpen)) Draw();
                banner.text=stage==Stage.Hub ? "СТАНЦИЯ    /    ХОСТ" :
                    $"СМЕНА   {link.Shift:00}     /     {Mathf.CeilToInt(link.Remaining)} с     •     Таймер идёт";
            }
            if(!open && link.Lab.Tuning.Active && badge==null && EnsureCanvas())
            {
                badge=Label(canvas,link.Leader ? "ТЕСТ    /    Без сохранения     F8" : "ТЕСТ    /    Без сохранения",0,0,380,17,Gold);
                badge.rectTransform.anchorMin=badge.rectTransform.anchorMax=new Vector2(.5f,1);
                badge.rectTransform.anchoredPosition=new Vector2(0,-16);
                badge.alignment=TextAlignmentOptions.Center;
                badge.outlineWidth=.2f;
            }
        }

        private bool EnsureCanvas()
        {
            if(canvas!=null) return true;
            font=stage==Stage.Hub ? FindFirstObjectByType<StationScene>()?.DeveloperFont :
                FindFirstObjectByType<EclipseHud>()?.DeveloperFont;
            if(font==null) return false;
            var go=new GameObject("Development",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas=(RectTransform)go.transform;
            var overlay=go.GetComponent<Canvas>();
            overlay.renderMode=RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder=320;
            var scaler=go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution=new Vector2(1360,820);
            return true;
        }

        private void Close()
        {
            if(!open) return;
            open=false;
            closedFrame=Time.frameCount;
            stationClub=null;
            if(window!=null) Destroy(window.gameObject);
            window=null;
        }

        private void Open()
        {
            open=true;
            window=Box(canvas,0,0,0,0,new Color(.004f,.012f,.026f,.82f));
            window.anchorMin=Vector2.zero;
            window.anchorMax=Vector2.one;
            var panel=Box(window,0,0,1130,714,Ink);
            Label(panel,"Панель разработчика",-311,307,430,31,Color.white);
            banner=Label(panel,"",173,307,446,19,Cyan);
            Button(panel,"F8   Закрыть",452,307,148,Close);
            status=Label(panel,"",0,-318,1046,18,Gold);
            page=0;
            Refresh();
        }

        private void Refresh(string message=null)
        {
            revision=link.Lab.Revision;
            draft=new DeveloperBalance{Active=true};
            link.Lab.Tuning.Percent.CopyTo(draft.Percent,0);
            seconds=link.Duration;
            melt=link.Progress.Melted;
            green=link.Progress.Green;
            tier=0;
            Draw();
            status.text=message ?? (link.Lab.Tuning.Active ? "Тестовый мир    •    Автосохранение отключено. Возврат к исходному миру доступен в хабе." :
                "Первое изменение отключит сохранение. В хабе можно вернуть мир до тестовой смены.");
        }

        private void Draw()
        {
            confirm=false;
            if(body!=null)
            {
                body.gameObject.SetActive(false);
                Destroy(body.gameObject);
            }
            body=Rect(window,0,0,1100,580);
            for(int i=0;i<Pages.Length;i++)
            {
                int index=i;
                Button(body,Pages[i],-422+i*211,240,202,()=>{page=index;Refresh();},page==i);
            }
            Rule(196);
            Rule(-275);
            switch(page)
            {
                case 0: Crew(); break;
                case 1: Tools(); break;
                case 2: ResearchPage(); break;
                case 3: World(); break;
                case 4: BasePage(); break;
            }
        }

        private void BasePage()
        {
            Heading("Двери базы",151);
            if(stage!=Stage.Hub || stationClub==null)
            {
                Note("Вернитесь на корабль, чтобы открыть музей и оранжерею.",83);
                return;
            }
            museumOpen=stationClub.MuseumOpen;
            gardenOpen=stationClub.GardenOpen;
            Note("Открытые двери доступны всему экипажу до следующего вылета.",101);
            void Room(int x,string room,string deck,string action,bool opened,bool museum)
            {
                var card=Box(body,x,-31,506,188,Card);
                Label(card,room,0,52,448,25,Color.white);
                Label(card,deck,0,13,448,18,Muted);
                if(opened) Label(card,"Дверь открыта",0,-45,448,20,Cyan).alignment=TextAlignmentOptions.Center;
                else Button(card,action,0,-45,448,()=>OpenRooms(museum,!museum),true);
            }
            Room(-268,"Музей","Нижняя палуба, слева от лестницы","Открыть музей",museumOpen,true);
            Room(268,"Оранжерея","Верхняя палуба, справа от игровой","Открыть оранжерею",gardenOpen,false);
            if(!museumOpen && !gardenOpen)
                Button(body,"Открыть обе двери",0,-178,328,()=>OpenRooms(true,true));
            Note("Номер смены и прогресс таяния льда останутся прежними.",-237);
        }

        private void OpenRooms(bool museum,bool garden)
        {
            if(stationClub==null || link.Target!=Stage.Hub || !run.CanTune || link.Aboard) return;
            if(!link.Lab.Tuning.Active && !run.ApplyTest(draft,link.Duration,link.Lab.Science,0)) return;
            stationClub.OpenForTest(museum,garden);
            Refresh("Доступ открыт для экипажа    •    Тестовый мир без сохранения");
        }

        private void Crew()
        {
            Label(body,"Параметр",-396,157,256,19,Muted);
            Label(body,"Исходное",-199,157,125,17,Muted);
            Label(body,"Новое значение",420,157,198,17,Muted).alignment=TextAlignmentOptions.Right;
            Row("Скорость на планете",96,DeveloperBalance.Speed,n=>$"{SurfaceSession.WalkSpeed*n/100:0.00} м/с");
            Row("Награда за смену",29,DeveloperBalance.Reward,n=>$"× {n/100f:0.00}");
            SliderRow("Длительность смены",-38,5,Mathf.Max(600,link.Duration),seconds,
                run.NaturalDuration+" с",n=>{seconds=n;return n+" с";});
            Note("Скорость ходьбы и бега меняется и в хабе. Награда пересчитывается в конце смены.",-107);
            Note("Таймер сохраняет прошедшее время. Если новая длительность меньше, смена закончится сразу.",-145);
            ApplyButtons();
        }

        private void Tools()
        {
            for(int i=0;i<FieldGuide.Count;i++)
            {
                int k=i;
                Button(body,FieldGuide.Name((FieldTool)i),-396+i*264,152,258,()=>{tool=k;Draw();},tool==i);
            }
            var item=(FieldTool)tool;
            var basic=link.Lab.StandardTool(item,item==FieldTool.Water || item==FieldTool.Duo && water);
            int i0=DeveloperBalance.Tool(item);
            Row("Радиус",83,i0,n=>$"{Mathf.Min(4,basic.Radius*n/100):0.00} м");
            Row("Дальность",16,i0+1,n=>$"{basic.Reach*n/100:0.00} м");
            Row("Мощность",-51,i0+2,n=>$"{basic.Power*n:0.#} %");
            if(item==FieldTool.Duo)
                Button(body,water ? "Показать нагрев" : "Показать полив",-410,-122,224,()=>{water=!water;Draw();});
            Label(body,item==FieldTool.Duo ? "Множители общие для двух режимов. Сейчас показан "+(water ? "полив." : "нагрев.") :
                link.Lab.HasTool(item) ? "Слева исходные значения, справа новые. Изменения действуют сразу. Радиус до 4 м." :
                "Инструмент пока закрыт. Настройки вступят в силу при получении.",
                item==FieldTool.Duo ? 110 : 0,-122,item==FieldTool.Duo ? 770 : 1040,18,Muted);
            ApplyButtons();
        }

        private void ApplyButtons()
        {
            Button(body,"Исходные значения",-381,-218,280,()=>{
                if(page==0) {draft.Percent[0]=draft.Percent[1]=100;seconds=run.NaturalDuration;}
                else Array.Fill(draft.Percent,100,2,DeveloperBalance.Count-2);
                Draw();
                status.text="Значения подготовлены. Нажмите «Применить», чтобы вернуть их всему экипажу.";
            });
            Button(body,"Отменить правки",-99,-218,245,()=>Refresh());
            Button(body,"Применить для всех",354,-218,332,()=>Apply(0,0),true);
        }

        private void Apply(int delta,int unlock)
        {
            if(!run.ApplyTest(draft,seconds,link.Lab.Science+delta,unlock)) return;
            Refresh("Применено для экипажа    •    Изменения действуют только в тестовом мире");
        }

        private void ResearchPage()
        {
            Heading($"Очки науки     {link.Lab.Science:N0}",152);
            int[] amounts={-1000,-100,100,1000,10000,100000};
            for(int i=0;i<amounts.Length;i++)
            {
                int value=amounts[i];
                Button(body,value.ToString("+#,0;-#,0"),-440+i*176,86,166,()=>Apply(value,0));
            }
            Note("Кнопки сразу меняют общий баланс. За них не начисляется вклад в смену.",27);
            Rule(-12);
            Heading("Открыть улучшения без оплаты",-59);
            if(stage==Stage.Hub)
            {
                string[] titles={"Все инструменты","Маршруты и дроны","Оба полюса","Всё на максимум"};
                for(int i=0;i<4;i++)
                {
                    int level=i+1;
                    Button(body,titles[i],-396+i*264,-127,256,()=>Apply(0,level));
                }
                Note("Каждый этап открывает предыдущие. Инструменты доступны со следующей высадки.",-202);
            }
            else Note("Открывать оборудование и маршруты можно в хабе после смены.",-130);
        }

        private void World()
        {
            if(stage!=Stage.Hub)
            {
                Heading("Сценарии планеты",140);
                Note("Вернитесь в хаб, чтобы изменить рельеф, открыть поздний этап или восстановить мир.",76);
                return;
            }
            string[] scenarios={"Свои параметры","Море","Дроны","Полюса","Финал"};
            Heading("Тестовая планета    /    "+scenarios[tier],155);
            string[] labels={"Старт","Море","Дроны","Полюса","Финал"};
            float[] ice={0,IceOcean.UnlockFraction,.03f,.10f,1},plants={0,0,.01f,.05f,1};
            for(int i=0;i<5;i++)
            {
                int k=i;
                Button(body,labels[i],-422+i*211,97,202,()=>{
                    tier=k; melt=ice[k];green=plants[k];Draw();
                    status.text=k==0 ? "Чистый рельеф. Купленные улучшения сохранятся." :
                        "Сценарий добавит улучшения выбранного этапа. Уже открытые останутся.";
                });
            }
            SliderRow("Растоплено льда",29,0,10000,Mathf.RoundToInt(melt*10000),Percent(link.Progress.Melted),
                n=>{melt=n/10000f;confirm=false;return Percent(melt);});
            SliderRow("Озеленено суши",-33,0,10000,Mathf.RoundToInt(green*10000),Percent(link.Progress.Green),
                n=>{green=n/10000f;confirm=false;return Percent(green);});
            Note("Слева текущий мир. Тест создаёт новый рельеф без прежних тоннелей и посадок.",-95);
            Note("Прогресс округляется до участка. Для зелени дополнительно растает лёд над сушей.",-132);
            if(run.CanRestore)
                Button(body,"Вернуть исходный мир",-357,-216,332,()=>Confirm(true));
            Button(body,"Сменить тестовый мир",353,-216,338,()=>Confirm(false),true);
        }

        private bool restore;
        private void Confirm(bool revert)
        {
            if(!confirm || restore!=revert)
            {
                restore=revert;
                confirm=true;
                status.text="Весь экипаж вернётся в хаб. Нажмите ту же кнопку ещё раз для подтверждения.";
                return;
            }
            if(revert) run.RestoreTest();
            else run.LoadTest(melt,green,tier);
            Close();
        }

        private static string Percent(float value) => (value*100).ToString("0.##")+" %";

        private void Row(string title,int y,int key,Func<int,string> format)
        {
            SliderRow(title,y,DeveloperBalance.Lower(key),DeveloperBalance.Upper(key),draft.Percent[key],
                format(100),n=>{draft.Percent[key]=n;return format(n);});
        }

        private void SliderRow(string title,int y,int min,int max,int value,string initial,Func<int,string> set)
        {
            Label(body,title,-395,y,256,20,Color.white);
            Label(body,initial,-199,y,125,18,Muted);
            var output=Label(body,"",442,y,158,22,Cyan);
            output.alignment=TextAlignmentOptions.Right;
            var area=Box(body,96,y,390,38,Color.clear);
            Box(area,0,0,390,5,Card);
            var handle=Box(area,0,0,14,-6,Cyan);
            // Slider stretches the handle to the height of its track.
            var slider=area.gameObject.AddComponent<Slider>();
            slider.navigation=new Navigation{mode=Navigation.Mode.None};
            slider.transition=Selectable.Transition.None;
            slider.minValue=min;
            slider.maxValue=max;
            slider.wholeNumbers=true;
            slider.handleRect=handle;
            slider.SetValueWithoutNotify(value);
            void Change(float n) => output.text=set(Mathf.RoundToInt(n));
            Change(slider.value);
            slider.onValueChanged.AddListener(Change);
            Button(body,"−",-125,y,42,()=>slider.value--);
            Button(body,"+",318,y,42,()=>slider.value++);
        }

        private void Heading(string text,int y) => Label(body,text,0,y,1046,23,Color.white);
        private void Note(string text,int y) => Label(body,text,0,y,1046,18,Muted);
        private void Rule(int y) => Box(body,0,y,1046,2,Card);

        private static RectTransform Rect(Transform parent,float x,float y,float width,float height)
        {
            var r=(RectTransform)new GameObject("Element",typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.anchoredPosition=new Vector2(x,y);
            r.sizeDelta=new Vector2(width,height);
            return r;
        }

        private static RectTransform Box(Transform parent,float x,float y,float width,float height,Color color)
        {
            var rect=Rect(parent,x,y,width,height);
            rect.gameObject.AddComponent<Image>().color=color;
            return rect;
        }

        private TMP_Text Label(Transform parent,string text,float x,float y,float width,int size,Color color)
        {
            var label=Rect(parent,x,y,width,46).gameObject.AddComponent<TextMeshProUGUI>();
            label.font=font;
            label.text=text;
            label.fontSize=size;
            label.enableAutoSizing=true;
            label.fontSizeMax=size;
            label.fontSizeMin=size-4;
            label.color=color;
            label.alignment=TextAlignmentOptions.MidlineLeft;
            label.raycastTarget=false;
            return label;
        }

        private void Button(Transform parent,string text,float x,float y,int width,UnityEngine.Events.UnityAction click,bool highlight=false)
        {
            var box=Box(parent,x,y,width,44,Color.white);
            box.name=text;
            var button=box.gameObject.AddComponent<Button>();
            var colors=button.colors;
            colors.fadeDuration=0;
            colors.normalColor=highlight ? Cyan : Card;
            colors.highlightedColor=highlight ? Color.white : new Color(.15f,.30f,.39f);
            colors.pressedColor=Gold;
            colors.selectedColor=colors.normalColor;
            button.targetGraphic=box.GetComponent<Image>();
            button.colors=colors;
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            button.onClick.AddListener(click);
            Label(box,text,0,0,width-6,19,highlight ? Ink : Color.white).alignment=TextAlignmentOptions.Center;
        }
    }
}
#endif
