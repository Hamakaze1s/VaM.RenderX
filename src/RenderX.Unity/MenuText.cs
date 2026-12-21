using UnityEngine;
using UnityEngine.UI;

namespace RenderX
{
    // Single-line controls. Center the rendered glyphs, leaving the raycast surface unchanged.
    public sealed class MenuText : Text
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            var v = new UIVertex();
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            for (int i = 0; i+3 < mesh.currentVertCount; i+=4)
            {
                mesh.PopulateUIVertex(ref v,i);
                var a = v.position;
                mesh.PopulateUIVertex(ref v,i+2);
                var b = v.position;
                if (a.x == b.x || a.y == b.y) continue;
                low = Mathf.Min(low,Mathf.Min(a.y,b.y));
                high = Mathf.Max(high,Mathf.Max(a.y,b.y));
                left = Mathf.Min(left,Mathf.Min(a.x,b.x));
                right = Mathf.Max(right,Mathf.Max(a.x,b.x));
            }
            if (high < low) return;
            var rect = rectTransform.rect;
            var offset = new Vector3(alignment == TextAnchor.MiddleLeft ? rect.xMin-left : rect.center.x-(left+right)*.5f,
                                     rect.center.y-(low+high)*.5f,0);
            for (int i=0; i<mesh.currentVertCount; ++i)
            {
                mesh.PopulateUIVertex(ref v,i);
                v.position += offset;
                mesh.SetUIVertex(v,i);
            }
        }
    }
}
