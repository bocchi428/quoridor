using UnityEngine;
using UnityEngine.UI;

// Center the visible glyphs, including Korean font bearings, inside a uGUI button label.
// TextAnchor.MiddleCenter alone centers the font's line box rather than its visible characters.
[RequireComponent(typeof(Text))]
public sealed class QuoridorButtonTextCenter : BaseMeshEffect
{
    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive() || mesh.currentVertCount == 0) return;
        Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        UIVertex first = new UIVertex(), opposite = new UIVertex();
        for (int i = 0; i + 3 < mesh.currentVertCount; i += 4)
        {
            mesh.PopulateUIVertex(ref first, i);
            mesh.PopulateUIVertex(ref opposite, i + 2);
            if (Mathf.Abs(first.position.x - opposite.position.x) < .001f ||
                Mathf.Abs(first.position.y - opposite.position.y) < .001f) continue;
            for (int j = 0; j < 4; j++)
            {
                mesh.PopulateUIVertex(ref first, i + j);
                min = Vector2.Min(min, first.position);
                max = Vector2.Max(max, first.position);
            }
        }
        if (float.IsInfinity(min.x)) return;
        Vector2 offset = ((RectTransform)transform).rect.center - (min + max) * .5f;
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref first, i);
            first.position += new Vector3(offset.x, offset.y, 0);
            mesh.SetUIVertex(first, i);
        }
    }
}
