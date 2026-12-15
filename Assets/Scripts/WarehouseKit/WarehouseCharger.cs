using UnityEngine;

namespace PhysicalAI.WarehouseKit
{
    // Charging station at the goal (visual only): the light and the emissive parts pulse slowly. Its origin is the centre of the top
    // surface under the goal volume; Fit keeps the post and the pad on that top surface.
    public sealed class WarehouseCharger : MonoBehaviour
    {
        public const float PostBehind=.42f,PadSize=.5f; // post 0.42 m behind the goal centre (outside the 0.6 m goal volume) when the top is deep enough
        [SerializeField] Light glow;[SerializeField] Renderer[] emissive=new Renderer[0];[SerializeField] Color color=new Color(.2f,1f,.55f);
        [SerializeField] Transform pad,post;
        MaterialPropertyBlock block;
        public void Configure(Light light,Renderer[] parts,Color c,Transform padGroup,Transform postGroup){glow=light;emissive=parts;color=c;pad=padGroup;post=postGroup;}
        // behind: distance from the charger origin to the back edge (+z) of the top surface; smallest: the top surface's smaller side.
        public void Fit(float behind,float smallest)
        {
            if(post!=null)post.localPosition=new Vector3(0,0,Mathf.Clamp(behind-.07f,0,PostBehind));
            if(pad!=null){float k=Mathf.Clamp((smallest-.04f)/PadSize,.2f,1);pad.localScale=new Vector3(k,1,k);}
        }
        void Update()
        {
            float k=.75f+.25f*Mathf.Sin(Time.time*2.2f);if(glow!=null)glow.intensity=1.6f*k;
            block??=new MaterialPropertyBlock();
            foreach(var r in emissive){if(r==null)continue;r.GetPropertyBlock(block);block.SetColor("_EmissionColor",color*(2.5f*k));r.SetPropertyBlock(block);}
        }
    }
}
