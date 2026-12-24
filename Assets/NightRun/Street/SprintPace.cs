using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotgunNeko.Night
{
    // Only the discharge times from a completed personal best are retained.
    // The comparison is frozen for this attempt, including its scorecard.
    internal sealed class SprintPace
    {
        const string Key="neko.market.sprint-times.v1";
        readonly List<int> current=new(32);
        int[] best, opponent;
        public bool HasOpponent => opponent!=null;
        public int PreviousTotal => opponent?.Length??0;

        static int Stamp(float seconds)=>Mathf.Clamp(Mathf.RoundToInt(seconds*100),0,6000);

        public void Load(int record)
        {
            if (record<=0 || Application.isBatchMode) return;
            try { Restore(PlayerPrefs.GetString(Key,""),record); }
            catch (PlayerPrefsException) { best=null; }
        }

        public void Restore(string saved, int record)
        {
            best=null;
            // Older builds saved the total only. Keep that record even if
            // there are no usable splits, or storage was interrupted.
            if (record<=0 || string.IsNullOrEmpty(saved) || saved.Length>4096) return;
            string[] tokens=saved.Split(',');
            if (tokens.Length!=record) return;
            var stamps=new int[tokens.Length];
            for(int i=0;i<tokens.Length;i++)
                if (!int.TryParse(tokens[i],out stamps[i]) || stamps[i]<0 || stamps[i]>6000 ||
                    (i>0 && stamps[i]<stamps[i-1])) return;
            best=stamps;
        }

        public void Begin()
        {
            current.Clear();
            opponent=best;
        }

        public void Fired(float seconds) => current.Add(Stamp(seconds));

        public bool Finish(bool survived,int previousRecord)
        {
            if(!survived || current.Count==0 || current.Count<previousRecord ||
                current.Count==previousRecord && best!=null) return false;
            best=current.ToArray();
            return true;
        }

        public void Write()
        {
            if(best!=null) PlayerPrefs.SetString(Key,string.Join(",",best));
        }

        public int PreviousAt(float seconds)
        {
            if (opponent==null) return 0;
            int count=0, at=Stamp(seconds);
            while(count<opponent.Length && opponent[count]<=at) count++;
            return count;
        }

        public int CurrentAt(float seconds)
        {
            int count=0, at=Stamp(seconds);
            while(count<current.Count && current[count]<=at) count++;
            return count;
        }
    }
}
