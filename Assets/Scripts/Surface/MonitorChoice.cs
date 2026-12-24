using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal static class MonitorChoice
    {
        const string NameKey="WindowDisplayName", IndexKey="WindowDisplayIndex";
        static readonly List<DisplayInfo> displays=new();
        static bool moving;

        static int Refresh()
        {
            displays.Clear();
            if (Application.isEditor || Application.isBatchMode) return -1;
            Screen.GetDisplayLayout(displays);
            return displays.IndexOf(Screen.mainWindowDisplayInfo);
        }

        internal static void Restore()
        {
            int current=Refresh();
            if (displays.Count<2) return;
            int index=PlayerPrefs.GetInt(IndexKey,0);
            string name=PlayerPrefs.GetString(NameKey,"");
            if (string.IsNullOrEmpty(name)) index=0;
            else if (index<0 || index>=displays.Count || displays[index].name!=name)
                index=displays.FindIndex(d=>d.name==name);
            if (index<0) index=0;
            if (index!=current) Move(index,null);
        }

        internal static void Show(TMP_Text label)
        {
            int i=Refresh();
            if (Application.isEditor || Application.isBatchMode)
                label.text="Монитор   ·   в Windows-сборке";
            else if (i<0) label.text="Монитор   ·   авто";
            else label.text=$"Монитор {i+1}/{displays.Count}    {displays[i].width} × {displays[i].height}";
        }

        internal static void Cycle(TMP_Text label,int step)
        {
            if (moving) return;
            int current=Refresh();
            if (displays.Count<2) { Show(label); return; }
            int next=(Mathf.Max(0,current)+step+displays.Count)%displays.Count;
            Move(next,label);
        }

        static void Move(int index,TMP_Text label)
        {
            var display=displays[index];
            PlayLog.Event($"display move index={index} size={display.width}x{display.height}");
            var position=Screen.fullScreen ? Vector2Int.zero : new Vector2Int(
                Mathf.Max(0,(display.width-Screen.width)/2),Mathf.Max(0,(display.height-Screen.height)/2));
            moving=true;
            if (label) label.text="Переключение…";
            AsyncOperation op;
            try { op=Screen.MoveMainWindowTo(display,position); }
            catch (System.Exception ex) when (ex is UnityException or System.ArgumentException or System.NotSupportedException)
            {
                Debug.LogWarning("Не удалось переключить монитор. "+ex.Message);
                op=null;
            }
            if (op==null)
            {
                PlayLog.Event("display move failed");
                moving=false;
                if (label) label.text="Монитор недоступен";
                return;
            }
            bool remember=label!=null;
            op.completed+=_=>{
                moving=false;
                int actual=Refresh();
                if (remember && actual>=0 && displays[actual].Equals(display))
                {
                    PlayerPrefs.SetString(NameKey,display.name);
                    PlayerPrefs.SetInt(IndexKey,actual);
                    PlayerPrefs.Save();
                }
                if (label) Show(label);
            };
        }
    }
}
