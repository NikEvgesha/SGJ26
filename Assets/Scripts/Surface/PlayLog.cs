using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Bounded and local until the player explicitly submits a report.
    // Never copy raw Player.log, lobby codes, chat, user names or command lines.
    internal static class PlayLog
    {
        private static readonly Queue<string> lines=new();
        private static readonly System.Diagnostics.Stopwatch clock=new();
        private static int size;
        private static string lastFault;
        private static long lastFaultTime;
        private static readonly Regex frame=new(@"(?:LittlePlanet\.)[a-zA-Z0-9_<>.:+`]+",RegexOptions.CultureInvariant);
        private static readonly Regex typeName=new(@"^[a-zA-Z.]{1,70}Exception\b");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Application.logMessageReceivedThreaded-=Fault;
            lock(lines)
            {
                lines.Clear();
                size=0;
                lastFault=null;
                clock.Restart();
            }
            Application.logMessageReceivedThreaded+=Fault;
        }

        internal static void Event(string text)
        {
            lock(lines)
            {
                string line=$"{clock.ElapsedMilliseconds,8} ms  "+text;
                if (line.Length>420) line=line.Substring(0,420);
                lines.Enqueue(line);
                size+=line.Length+1;
                while (size>23000 || lines.Count>350) size-=lines.Dequeue().Length+1;
            }
        }

        private static void Fault(string message,string stack,LogType type)
        {
            if (type==LogType.Log) return;
            // Keep only exception types and project methods. Unity error strings
            // and source locations can contain arbitrary player data.
            var result=new StringBuilder(type.ToString());
            var name=typeName.Match(message??"");
            if (name.Success) result.Append(' ').Append(name.Value);
            var match=frame.Match(stack??"");
            for (int i=0;i<5 && match.Success;i++,match=match.NextMatch())
                result.Append(" / ").Append(match.Value);
            lock(lines)
            {
                string line=result.ToString();
                if (lastFault==line && clock.ElapsedMilliseconds-lastFaultTime<2000) return;
                lastFault=line;
                lastFaultTime=clock.ElapsedMilliseconds;
                Event(line);
            }
        }

        internal static string Snapshot()
        {
            lock(lines) return string.Join("\n",lines);
        }
    }
}
