#if UNITY_EDITOR
using System;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal static class DeveloperBalanceTests
    {
        private static void Check(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException(reason);
        }

        [UnityEditor.MenuItem("Tools/Little Planet/Проверить панель разработчика")]
        internal static void Run()
        {
            double now=0;
            var a=new ClubTests.Wire{LocalPeerId=1};
            using var host=new ExpeditionLink(a,()=>now);
            host.Tick();
            host.Arrive();
            var defaults=host.Lab.Tool(false);
            var tuning=new DeveloperBalance{Active=true};
            tuning.Percent[DeveloperBalance.Speed]=150;
            tuning.Percent[DeveloperBalance.Reward]=200;
            for(int i=0;i<4;i++)
            {
                int k=DeveloperBalance.Tool((FieldTool)i);
                tuning.Percent[k]=150;
                tuning.Percent[k+1]=200;
                tuning.Percent[k+2]=300;
            }
            Check(host.Tune(tuning,45,450,1),"apply in hub");
            Check(host.Lab.Science==450 && host.Lab.HasDuo && host.Lab.TotalMelted==0,"early tool grant");
            foreach(FieldTool tool in Enum.GetValues(typeof(FieldTool)))
            {
                bool water=tool==FieldTool.Water;
                var basic=host.Lab.StandardTool(tool,water);
                var actual=host.Lab.Tool(tool,water);
                Check(Mathf.Approximately(actual.Power,3*basic.Power) && Mathf.Approximately(actual.Reach,2*basic.Reach) &&
                    Mathf.Approximately(actual.Radius,1.5f*basic.Radius),"tool "+tool);
            }
            Check(host.SetAboard(true,StationView.Hatch),"boarding");
            host.Go(Stage.Planet);
            host.Arrive();
            host.ConfirmLanding();
            host.Tick();
            Check(host.Running && host.Remaining==45,"duration");
            a.Guests[2]=new ClubTests.Wire{LocalPeerId=2,Other=a};
            using var guest=new ExpeditionLink(a.Guests[2],()=>now);
            now++;
            host.Tick();
            guest.Arrive();
            guest.Tick();
            Check(guest.Running && guest.Lab.HasDuo && guest.Lab.Science==450 &&
                guest.Lab.Tuning.Percent[0]==150 && guest.Lab.Tool(false).Reach==defaults.Reach*2,"late join");
            Check(!guest.Tune(tuning,300,800,0) && guest.Duration==45,"guests cannot tune");
            Check(!host.Tune(tuning,90,8,2),"upgrade only in hub");
            Check(host.Tune(tuning,60,650,0) && host.Remaining==59,"preserve elapsed");
            host.Tick();
            Check(guest.Remaining==59 && guest.Lab.Science==650,"live sync");
            var invalid=new DeveloperBalance{Active=true};
            invalid.Percent[0]=0;
            Check(!host.Tune(invalid,30,0,0) && host.Duration==60,"reject invalid speed");
            host.Stats.Credit(1,4);
            host.Lab.Settle(4,0,4);
            now+=61;
            host.Tick();
            Check(guest.Target==Stage.End && guest.Lab.BaseReward==64 && guest.Lab.Science==714,"reward sync");
            host.Go(Stage.Hub);
            host.Arrive();
            host.ReplaceTestWorld(new WorldSave{Duration=30});
            host.Arrive();
            host.Tick();
            Check(!guest.Lab.Tuning.Active && guest.Lab.Tool(false).Reach==defaults.Reach &&
                guest.TestEpoch==host.Visit && guest.Target==Stage.Hub && guest.Duration==30,"restore");
            Check(host.Tune(tuning,30,200,4) && host.Duration==80 &&
                host.Lab.Level(Research.Poles)==1 && host.Lab.Tool(FieldTool.Duo).Radius<=4,"endgame");
            host.Go(Stage.Menu);
            Check(!host.Lab.Tuning.Active && host.TestEpoch==0,"menu reset");
            Debug.Log("T2 passed: host authority, all tools, live timer, wallet, late join, rewards, reset and endgame.");
        }
    }
}
#endif
