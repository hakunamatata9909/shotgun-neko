using UnityEngine;

namespace ShotgunNeko.World
{
    internal sealed partial class MarketScenery
    {
        int artCount;
        bool hasArt;

        // Each neighbourhood has a larger identifying mural. At street level
        // these sit on blank side walls, leaving storefront names and windows free.
        void HangPoster(Bounds wall,Vector3 face,bool opening,int store,MeshRenderer[] surfaces)
        {
            if (!hasArt || wall.size.y<1.59f || wall.size.x<1.85f) return;
            int key=facadeNumber*13+stage*5;
            if (!opening && key%10>4) return;
            Vector3 outwards=opening || (key&1)==0 ? Vector3.back : Vector3.forward;
            Vector3 right=Vector3.Cross(outwards,up);
            var origin=new Vector3(wall.center.x,wall.min.y,wall.center.z)+outwards*wall.extents.z;
            int districtArt=stage-1;
            int index=opening ? districtArt : key%3==0 ? districtArt : (store+key/3)%6;
            float width=Mathf.Min(opening ? 1.52f : 1.84f,Mathf.Min(wall.size.x*.52f,wall.size.y-.32f));
            if (width<.93f) return;
            float radius=width*.5f;
            float y=Mathf.Min(wall.size.y-.15f-radius,radius+.46f);
            if (y<.76f) return;
            // The service box occupies the street-facing corner on the south wall.
            float travel=wall.extents.x-radius-.22f;
            for(int pass=0;pass<3;pass++)
            {
                float offset=pass==0 ? travel*.80f : pass==1 ? 0f : -travel*.8f;
                if(outwards.z<0 && wall.extents.x-.75f+offset<radius+.52f) continue;
                var center=origin+up*y-face*offset;
                var target=new Bounds(center+outwards*.11f,new Vector3(width+.09f,width+.12f,.18f));
                bool blocked=false;
                foreach(var part in surfaces)
                {
                    if (!part || !part.enabled || !part.bounds.Intersects(target)) continue;
                    blocked=true;
                    break;
                }
                if (blocked) continue;
                Poster(center,outwards,right,radius,index);
                artCount++;
                break;
            }
        }

        void Poster(Vector3 center, Vector3 facing, Vector3 along,float radius,int tile)
        {
            var c=center+facing*.048f;
            var x=along*radius;
            var y=up*radius;
            Spread(center+facing*.013f-up*.074f,along*(radius*1.64f),up*(radius*1.57f),new Color32(9,16,38,153));
            Panel(c-facing*.021f,1.095f,Ink);
            Panel(c-facing*.011f,1.051f,new Color32(221,236,247,96));
            const float margin=.006f;
            var uvBox=new Rect((tile%3)/3f+margin,(tile<3 ? .5f : 0)+margin,
                1f/3f-2*margin,.5f-2*margin);
            Quad(c-x-y,c-x+y,c+x+y,c+x-y,new Color32(253,253,255,101),4,uvBox);

            void Panel(Vector3 p, float scale,Color32 color)
            {
                Vector3 w=x*scale,h=y*scale;
                Quad(p-w-h,p-w+h,p+w+h,p+w-h,color);
            }
        }
    }
}

