//using UnityEngine;

//public sealed class SideClickProxy : MonoBehaviour
//{
//    public HoleFillInfo owner;
//    // 0=Left, 1=Right, 2=Back, 3=Front (cast to SimpleTerrainDig.EdgeSide)
//    public int side;

//    SimpleTerrainDig _dig;

//    void Awake()
//    {
//#if UNITY_2023_1_OR_NEWER
//        _dig = Object.FindFirstObjectByType<SimpleTerrainDig>();
//#else
//        _dig = Object.FindObjectOfType<SimpleTerrainDig>();
//#endif
//    }

//    void OnMouseOver()
//    {
//        if (_dig == null || owner == null) return;
//        _dig.OnProxyHover(owner, (SimpleTerrainDig.EdgeSide)side);
//    }

//    void OnMouseExit()
//    {
//        if (_dig == null) return;
//        _dig.ProxyHidePreview();
//    }

//    void OnMouseDown()
//    {
//        if (_dig == null || owner == null) return;
//        _dig.OnProxyClicked(owner, (SimpleTerrainDig.EdgeSide)side);
//    }
//}