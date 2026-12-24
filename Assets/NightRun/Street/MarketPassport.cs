using UnityEngine;

namespace ShotgunNeko.Night
{
    // Each bit belongs to one permanent, cosmetic keepsake. A completed
    // objective can be earned on a loss as well. Quitting a run never banks it.
    internal sealed class MarketPassport
    {
        const string Key="neko.market.souvenir.v1";
        const int Mask=(1<<6)-1;
        static readonly int[] Needs={0,1,3,6};
        int collected;
        public int Fresh { get; private set; }
        public int Colour { get; private set; }

        public MarketPassport()
        {
            if (Application.isBatchMode) return;
            try
            {
                int value=PlayerPrefs.GetInt(Key,0);
                if (value<0) return;
                collected=value&Mask;
                int chosen=value>>8;
                if (CanWear(chosen)) Colour=chosen;
            }
            catch (PlayerPrefsException) { }
        }

        public bool Has(int index) => (collected & (1<<index))!=0;
        public bool IsFresh(int index) => (Fresh & (1<<index))!=0;
        public int Count => CountBits(collected);
        public int Added => CountBits(Fresh);
        public static int Required(int colour) => Needs[colour];
        public bool CanWear(int colour) => (uint)colour<Needs.Length && Count>=Needs[colour];

        static int CountBits(int bits)
        {
            int count=0;
            while(bits!=0) { bits&=bits-1; count++; }
            return count;
        }

        public void Record(SearchJournal run, int bestAirChain, int fish, bool sprint, bool won, bool localPlayer)
        {
            int found=0;
            if(run.Kicks>0) found|=1;
            if(bestAirChain>=3) found|=2;
            if(run.Bosses>0) found|=4;
            if(sprint && won && run.GoldenShots>=3) found|=8;
            if(!sprint && fish>=4) found|=16;
            if(!sprint && won) found|=32;
            Fresh=found & ~collected;
            collected|=found;
            if (Fresh!=0 && localPlayer) Save();
        }

        public bool Pick(int colour,bool localPlayer)
        {
            if (!CanWear(colour)) return false;
            if (Colour==colour) return true;
            Colour=colour;
            if (localPlayer) Save();
            return true;
        }

        void Save()
        {
            if (Application.isBatchMode) return;
            try
            {
                PlayerPrefs.SetInt(Key,collected | (Colour<<8));
                PlayerPrefs.Save();
            }
            catch (PlayerPrefsException) { } // storage may be disabled inside the host frame
        }
    }
}
