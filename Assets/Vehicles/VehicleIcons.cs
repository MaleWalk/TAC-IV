using UnityEngine;
using UnityEngine.Rendering;

// Takes a picture of a vehicle from its side, with nothing behind it.
public static class VehicleIcons
{
    public const int Width = 768, Height = 320;

    public static RenderTexture Make(Vehicle v, Material material)
    {
        bool was = v.gameObject.activeSelf;
        if (!was) v.gameObject.SetActive(true);                // the shapes are built when it wakes up
        v.BuildForPicture();
        Matrix4x4 local = v.transform.worldToLocalMatrix;
        var parts = v.GetComponentsInChildren<MeshRenderer>();

        bool any = false;
        Bounds all = default;
        foreach (var r in parts)
        {
            var mesh = r.enabled ? r.GetComponent<MeshFilter>().sharedMesh : null;
            if (!mesh) continue;
            Matrix4x4 m = local * r.localToWorldMatrix;
            if (!mesh.isReadable) continue;
            foreach (var p in mesh.vertices)
            {
                Vector3 q = m.MultiplyPoint3x4(p);
                if (!any) { all = new Bounds(q, Vector3.zero); any = true; } else all.Encapsulate(q);
            }
        }

        var rt = new RenderTexture(Width, Height, 24) { name = v.title + " icon", antiAliasing = 8 };
        rt.Create();
        // Seen from the right: the front is on the right of the picture
        float half = Mathf.Max(all.extents.y, all.extents.z * Height / Width) * 1.06f;
        var place = Matrix4x4.TRS(all.center + Vector3.right * (all.extents.x + 10f), Quaternion.LookRotation(Vector3.left), new Vector3(1, 1, -1));
        var view = place.inverse;
        var lens = Matrix4x4.Ortho(-half * Width / Height, half * Width / Height, -half, half, 1f, all.size.x + 30f);
        var cmd = new CommandBuffer { name = "Vehicle icon" };
        cmd.SetRenderTarget(rt);
        cmd.ClearRenderTarget(true, true, Color.clear);
        var props = new MaterialPropertyBlock();
        props.SetMatrix("_IconVP", GL.GetGPUProjectionMatrix(lens, true) * view);
        foreach (var r in parts)
        {
            var mesh = r.enabled ? r.GetComponent<MeshFilter>().sharedMesh : null;
            if (!mesh) continue;
            var mats = r.sharedMaterials;
            props.SetMatrix("_IconModel", local * r.localToWorldMatrix);
            for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
            {
                if (!mats[i] || mesh.GetIndexCount(i) == 0) continue;
                props.SetColor("_IconColor", mats[i].GetColor("_BaseColor"));
                cmd.DrawMesh(mesh, Matrix4x4.identity, material, i, 0, props);
            }
        }
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        if (!was) v.gameObject.SetActive(false);
        return rt;
    }
}
