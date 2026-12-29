#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class StationScene
    {
        // Exercise the same footprint, prompt volumes and walk speed as Walk, without
        // changing the active scene, unlocking rooms or touching an expedition save.
        [UnityEditor.MenuItem("Tools/Little Planet/Проверить маршруты корабля")]
        internal static void CheckRoutes()
        {
            CheckApproach();
            CheckHockeyAisle();
            CheckSeatsAndBacks();
            CheckGardenWalk();
            var report=new StringBuilder("Маршруты корабля. До первого действия, без поворота и меню.");
            float sprint=WalkSpeed*FpsInput.Speed(true,0,1);
            void Record(string goal,float metres) =>
                report.Append($"\n{goal}    {metres:0.00} м    шаг {metres/WalkSpeed:0.00} с    бег {metres/sprint:0.00} с");

            for (int slot=0;slot<PlanetSteamSession.PlayerLimit;slot++)
                for (int mode=0;mode<3;mode++)
                {
                    bool back=mode!=0, shop=mode==2;
                    var start=StationView.Spawn(slot,back);
                    var direction=Quaternion.Euler(0,StationView.ArrivalYaw(slot,back,shop),0)*Vector3.forward;
                    for (int i=0;;i++)
                    {
                        var p=start+direction*(i*.05f);
                        if (i>150 || !StationView.FloorClear(p,false,false,false))
                            throw new InvalidOperationException($"Преграда на пути от места {slot+1} в режиме {mode} у {p}");
                        bool screen=StationView.AtTerminal(p);
                        if (!screen && !StationView.AtHatch(p)) continue;
                        if (screen!=shop) throw new InvalidOperationException($"Неверная первая подсказка у {p}");
                        if (slot==0) Record(!back?"Первый вылет":shop?"Возврат к улучшениям":"Повторный вылет",i*.05f);
                        break;
                    }
                }

            // Eight neighbours, distances in millimetres. Reject diagonal wall shortcuts.
            var names=new[]{"Аэрохоккей","Шашки","Дартс","Санузел","Дверь музея","Дверь оранжереи",
                "Гардероб","Окно","Скелет","Цветок","Кухня","Сводка","Мастерская"};
            bool Clear(int x,int z,bool open) =>
                StationView.FloorClear(new Vector3(x*.1f,StationView.EyeHeight,z*.1f),open,open,false);
            var origin=StationView.Spawn(0,true);
            foreach (bool open in new[]{false,true})
            {
                var todo=new SortedSet<(int cost,int x,int z)>();
                var seen=new HashSet<(int,int)>();
                var reached=new bool[names.Length];
                todo.Add((0,Mathf.RoundToInt(origin.x*10),Mathf.RoundToInt(origin.z*10)));
                while (todo.Count>0)
                {
                    var node=todo.Min;
                    todo.Remove(node);
                    var (cost,x,z)=node;
                    if (!seen.Add((x,z))) continue;
                    var p=new Vector3(x*.1f,StationView.EyeHeight,z*.1f);
                    void Mark(int id)
                    {
                        if (id<0 || reached[id]) return;
                        reached[id]=true;
                        if (open) Record(names[id],cost*.001f);
                    }
                    Mark(StationClub.Near(p));
                    if (AtWardrobe(p)) Mark(6);
                    switch (ExhibitAt(p))
                    {
                        case Exhibit.Planet: Mark(7); break;
                        case Exhibit.Skeleton: Mark(8); break;
                        case Exhibit.Bell: Mark(9); break;
                    }
                    if (p.x< -9.5f && p.z>6.9f) Mark(10);
                    if (Mathf.Abs(p.x+7.58f)<1.51f && p.z< -5.48f) Mark(11);
                    if (Mathf.Abs(p.x-14)<1.9f && Mathf.Abs(p.z+3.62f)<2.21f) Mark(12);
                    for (int i=-1;i<=1;i++)
                    for (int j=-1;j<=1;j++)
                    {
                        if (seen.Contains((x+i,z+j)) || !Clear(x+i,z+j,open)) continue;
                        bool diagonal=i*j!=0;
                        if (diagonal && (!Clear(x+i,z,open) || !Clear(x,z+j,open))) continue;
                        todo.Add((cost+(diagonal ? 141 : 100),x+i,z+j));
                    }
                }
                for (int i=0;i<names.Length;i++)
                {
                    bool expected=open || (i!=8 && i!=9);
                    if (reached[i]!=expected) throw new InvalidOperationException(
                        names[i]+(expected ? " недоступно" : " доступно в обход закрытой двери"));
                }
            }
            Debug.Log(report.ToString());
        }

        private static void CheckGardenWalk()
        {
            bool Clear(float x,float z,bool open=false) =>
                StationView.FloorClear(new Vector3(x,2.61f,z),false,open,false);
            for (int x=64;x<=179;x++)
            for (int z=46;z<=64;z++)
                if (!Clear(x*.1f,z*.1f))
                    throw new InvalidOperationException($"Преграда в проходе к оранжерее {x*.1f}, {z*.1f}");
            if (Clear(18.812f,5.658f) || Clear(9,StationClub.GardenZ,true) || Clear(12.85f,StationClub.GardenZ))
                throw new InvalidOperationException("Можно пройти сквозь кашпо, окно или закрытую дверь");
            for (int z=55;z<130;z++)
                if (!Clear(12.85f,z*.1f,true)) throw new InvalidOperationException("Центральный проход перекрыт");
            for (int x=66;x<=189;x++)
                if (!Clear(x*.1f,8.25f,true)) throw new InvalidOperationException("Проход перед грядками перекрыт");
        }

        private static void CheckSeatsAndBacks()
        {
            for (int i=0;i<StationSeats.All.Length;i++)
            {
                var seat=StationSeats.All[i];
                float top=i<2?StationSeats.Stool:StationSeats.Bench;
                bool Clear(Vector3 p,float rise) => StationView.FloorClear(p,false,false,false,rise);
                var p=seat.Base;
                if (Clear(p,0) || !Clear(p,top) || StationSeats.Height(p)!=top)
                    throw new InvalidOperationException($"Недоступно сиденье {i}");
                if (i<2) continue;
                p.z+=.65f;
                if (Clear(p,top) || !Clear(p,StationSeats.Back) || StationSeats.Height(p)!=StationSeats.Back)
                    throw new InvalidOperationException($"Недоступна спинка {i}");
            }
            if (StationView.FloorClear(ClubView.Board,false,false,false,StationSeats.Back))
                throw new InvalidOperationException("Можно пройти через стол для шашек");
        }

        private static void CheckHockeyAisle()
        {
            bool Clear(float x,float z) => StationView.FloorClear(new Vector3(x,0,z),false,false,false);
            // Cross from darts to checkers, including the wider gap directly beside the lamp.
            for (int i=-40;i<=60;i++)
            {
                float x=i*.05f;
                if (!Clear(x,11.5f) || !Clear(x,11.6f) || (x<=1.5f && !Clear(x,11.8f)))
                    throw new InvalidOperationException($"Перекрыт проход за аэрохоккеем при x={x}");
            }
            if (Clear(0,11.1f) || Clear(1.31f,12.2f) || Clear(2.5f,12.1f))
                throw new InvalidOperationException("Можно пройти сквозь аэрохоккей, тумбочку или диван");
        }

        private static void CheckApproach()
        {
            float last=float.PositiveInfinity;
            for (int i=0;i<=240;i++)
            {
                float t=i/240f;
                var pose=StationView.Approach(t);
                var nose=pose.rotation*Vector3.forward;
                if (pose.distance>last || pose.distance<0)
                    throw new InvalidOperationException($"Обратный ход при стыковке, t={t}");
                last=pose.distance;
                // The inner seal is 9.65 m from the pad. Allow 3 m for the tail.
                if (pose.distance>=6.65f && (nose.z<.9999f || pose.gate<1 || pose.stow<1 || pose.lift<1))
                    throw new InvalidOperationException($"Неверный заход в шлюз, t={t}");
                if ((pose.stow<1 || pose.lift<1) && (pose.distance>0 || nose.z>-.9999f))
                    throw new InvalidOperationException($"Ранний выпуск опор, t={t}");
            }
            var parked=StationView.Approach(1);
            if (parked.distance!=0 || parked.lift!=0 || parked.stow!=0 || parked.gate!=0 ||
                (parked.rotation*Vector3.right).x>-.9999f)
                throw new InvalidOperationException("Челнок не занял исходное место у трапа");
        }
    }
}
#endif
