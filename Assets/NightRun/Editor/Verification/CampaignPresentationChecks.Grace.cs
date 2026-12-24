using System.Collections;
using System.Linq;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static IEnumerator VerifyImpactGrace(Vector3[] corners)
        {
            PlayArea(Vector3.zero,corners,6,"Signal Watcher");
            for (int n=0; n<6; n++)
                city.Enemies.SpawnNormalAt(Intersection + Quaternion.Euler(0,n*60,0) * Vector3.forward * 1.7f);
            int full=player.Health;
            for (int i=0;i<220 && player.Health==full;i++) TickAI(1);
            int after=player.Health;
            Check(after==full-1 && city.Enemies.ImpactProtection>.99f,
                "A05/B04 the first actual hit starts one escape window");
            city.Enemies.Tick(0);
            yield return null;
            Check(Item("Contact protection").gameObject.activeInHierarchy && city.Enemies.ImpactProtection>.99f,
                "A06 the health strip shows contact protection. A stopped enemy clock preserves it.");
            TickAI(24);
            yield return null;
            Capture("recovery");
            Check(city.Enemies.ImpactProtection>.56f && city.Enemies.ImpactProtection<.60f &&
                LivingMachines().Count(m=>m.Phase!=MachinePhase.Tracking)>0,
                "A05 the displayed strip follows the director clock alongside other attacks");
            TickAI(32);
            Check(player.Health==after && city.Enemies.ImpactProtection>0 && city.Enemies.ImpactProtection<.03f,
                "A05 other contacts in the first 56 frames do not refresh protection or stack damage");
            TickAI(1);
            Check(city.Enemies.ImpactProtection==0 || player.Health<after,"A05 after .95s the next hostile contact is live again");
            for(int i=0;i<300 && player.Health==after;i++) TickAI(1);
            Check(player.Health<after && city.Enemies.ImpactProtection>0f,"B04 a follow-up can hurt the player again");
            city.Enemies.Clear();
            Check(city.Enemies.ImpactProtection==0,"B07 a new district never inherits contact protection");
        }
    }
}
