using LittlePlanet.PlanetSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LittlePlanet.UI
{
    internal sealed class BugReportWindow : MonoBehaviour
    {
        private BugReports reports;
        private TMP_FontAsset face;
        private TMP_InputField input;
        private TMP_Text counter,status;
        private Button submit,retry,folder,copy;
        private TMP_Text copyLabel;
        private float copiedUntil;
        private System.Action onClose;
        internal static BugReportWindow Current { get; private set; }

        internal static void Show(RectTransform canvas,TMP_FontAsset font,System.Action onClose=null)
        {
            if (Current!=null) return;
            var shade=Rect(canvas,"Bug report",0,0,0,0);
            shade.anchorMin=Vector2.zero;
            shade.anchorMax=Vector2.one;
            shade.gameObject.AddComponent<Image>().color=new Color(.01f,.025f,.055f,.92f);
            Current=shade.gameObject.AddComponent<BugReportWindow>();
            Current.onClose=onClose;
            Current.Build(font);
        }

        static RectTransform Rect(Transform parent,string name,float x,float y,float width,float height)
        {
            var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.anchoredPosition=new Vector2(x,y);
            r.sizeDelta=new Vector2(width,height);
            return r;
        }

        TMP_Text Text(Transform parent,string value,float y,int size,float w=600,float h=44)
        {
            var label=Rect(parent,"Label",0,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font=face;
            label.fontSize=size;
            label.text=value;
            label.richText=false;
            label.alignment=TextAlignmentOptions.Center;
            label.raycastTarget=false;
            return label;
        }

        Button Action(string caption,float x,float y,float w,UnityEngine.Events.UnityAction click,bool primary=false)
        {
            var r=Rect(transform,caption,x,y,w,54);
            var bg=r.gameObject.AddComponent<Image>();
            bg.color=primary ? new Color(1,.79f,.50f) : new Color(.21f,.33f,.46f);
            var button=r.gameObject.AddComponent<EclipseButton>();
            button.targetGraphic=bg;
            button.navigation=new Navigation {mode=Navigation.Mode.None};
            button.onClick.AddListener(click);
            Text(r,caption,0,19,w-12).color=primary ? new Color(.02f,.06f,.1f) : Color.white;
            return button;
        }

        private void Build(TMP_FontAsset font)
        {
            reports=Expedition.Current.GetComponent<BugReports>();
            face=font;
            Text(transform,"Завести баг",248,34);
            var line=Rect(transform,"Horizon",0,207,610,4);
            var glyph=line.gameObject.AddComponent<EclipseGlyph>();
            glyph.shape=EclipseGlyph.Shape.Horizon;
            glyph.raycastTarget=false;
            Text(transform,"Что произошло и как это повторить?",172,21).alignment=TextAlignmentOptions.Left;
            var field=Rect(transform,"Description",0,52,606,176);
            var bg=field.gameObject.AddComponent<Image>();
            bg.color=new Color(.13f,.24f,.34f,.78f);
            input=field.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic=bg;
            var area=Rect(field,"Viewport",0,0,574,144);
            area.gameObject.AddComponent<RectMask2D>();
            input.textViewport=area;
            input.textComponent=Text(area,"",0,20,574,144);
            input.textComponent.alignment=TextAlignmentOptions.TopLeft;
            var hint=Text(area,"Например, у задней стены хаба гость замер…",0,20,574,144);
            hint.alignment=TextAlignmentOptions.TopLeft;
            hint.color=new Color(.71f,.82f,.9f);
            input.placeholder=hint;
            input.richText=false;
            input.lineType=TMP_InputField.LineType.MultiLineNewline;
            input.characterLimit=BugReports.Limit;
            input.restoreOriginalTextOnEscape=false;
            input.text=reports.Draft;
            input.onValueChanged.AddListener(v=>{reports.Draft=v; Count();});
            counter=Text(transform,"",-56,16);
            counter.alignment=TextAlignmentOptions.Right;
            Count();
            Text(transform,"К описанию приложим версию игры, роль, этап и журнал последних событий и ошибок. Не указывай личные данные.",-95,18,600,62).color=hint.color;
            status=Text(transform,"",-150,17,620,48);
            status.color=new Color(1,.79f,.5f);
            copy=Action("Скопировать номер",198,-150,208,CopyNumber);
            copy.GetComponent<RectTransform>().sizeDelta=new Vector2(208,42);
            copyLabel=copy.GetComponentInChildren<TMP_Text>();
            copyLabel.fontSize=17;
            copy.gameObject.SetActive(false);
            Action("Назад",-155,-209,294,Close);
            submit=Action(reports.Configured ? "Отправить" : "Сохранить отчёт",155,-209,294,()=>{
                reports.Submit();
                input.SetTextWithoutNotify(reports.Draft);
                Count();
                Refresh();
            },true);
            retry=Action("Повторить отправку",155,-275,294,reports.Retry);
            folder=Action("Папка отчётов",-155,-275,294,()=>Application.OpenURL(new System.Uri(reports.Folder).AbsoluteUri));
            Refresh();
            input.ActivateInputField();
        }

        private void Count() => counter.text=$"{input.text.Length} / {BugReports.Limit}";
        private void CopyNumber()
        {
            if (reports.AcceptedId==null) return;
            GUIUtility.systemCopyBuffer=reports.AcceptedId;
            copiedUntil=Time.unscaledTime+2;
            Refresh();
        }

        private void Update() => Refresh();
        private void Refresh()
        {
            input.readOnly=reports.Busy;
            submit.interactable=!reports.Busy && !string.IsNullOrWhiteSpace(input.text);
            retry.gameObject.SetActive(reports.Pending && reports.Configured);
            retry.interactable=!reports.Busy;
            folder.gameObject.SetActive(reports.Pending);
            bool accepted=reports.AcceptedId!=null;
            if (copy.gameObject.activeSelf!=accepted)
            {
                copy.gameObject.SetActive(accepted);
                status.rectTransform.sizeDelta=new Vector2(accepted ? 388 : 620,48);
                status.rectTransform.anchoredPosition=new Vector2(accepted ? -109 : 0,-150);
                copiedUntil=0;
            }
            if (accepted) copyLabel.text=Time.unscaledTime<copiedUntil ? "Скопировано" : "Скопировать номер";
            status.text=reports.Status;
        }

        internal void Close()
        {
            Current=null;
            onClose?.Invoke();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
        private void OnDestroy() { if (Current==this) Current=null; }
    }
}
