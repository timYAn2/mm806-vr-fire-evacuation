// Engine-free data model of the house, the teleport graph and the hazard placement.
// Loaded from Resources/house_layout.json by Unity (JsonUtility) and by the Python tools,
// so the scene, the route rules and the analysis all read one source of truth.
using System;
using System.Collections.Generic;

namespace MM806.Core
{
    [Serializable]
    public class LayoutNode
    {
        public string id;
        public string label;
        public float x;
        public float z;
        public string route;
        public bool tutorial;
    }

    [Serializable]
    public class LayoutEdge
    {
        public string a;
        public string b;
        public string door;
        public bool blocked;

        public string Id { get { return a + "-" + b; } }
        public bool HasDoor { get { return !string.IsNullOrEmpty(door); } }
    }

    [Serializable]
    public class LayoutDoor
    {
        public string id;
        public string label;
        public float hinge_x;
        public float hinge_z;
        public string axis;
        public float width;
        public float swing;
        public bool open_initially;
        public bool tutorial;
        public bool hot;            // fire behind it: feels hot, glows and smokes at the gap (hazard cue only, never a rule)
        public string[] nodes;
    }

    [Serializable]
    public class LayoutZone
    {
        public string id;
        public string type;
        public string[] nodes;
    }

    [Serializable]
    public class LayoutWall
    {
        public float x1;
        public float z1;
        public float x2;
        public float z2;
    }

    [Serializable]
    public class LayoutRoom
    {
        public string name;
        public float x1;
        public float z1;
        public float x2;
        public float z2;
        public float r;
        public float g;
        public float b;
    }

    [Serializable]
    public class LayoutFire
    {
        public float x;
        public float z;
        public float radius;
    }

    [Serializable]
    public class LayoutSmoke
    {
        public float x1;
        public float z1;
        public float x2;
        public float z2;
        public float density;
    }

    [Serializable]
    public class HouseLayout
    {
        public string scenario_id;
        public string description;
        public string start_node;
        public float start_yaw_deg;
        public string assembly_node;
        public float default_time_limit_s;
        public float wall_height;
        public float wall_thickness;
        public LayoutNode[] nodes;
        public LayoutEdge[] edges;
        public LayoutDoor[] doors;
        public LayoutZone[] zones;
        public string[] decision_nodes;
        public LayoutWall[] walls;
        public LayoutRoom[] rooms;
        public LayoutFire[] fires;
        public LayoutSmoke[] smoke;

        [NonSerialized] private Dictionary<string, LayoutNode> nodeIndex;
        [NonSerialized] private Dictionary<string, LayoutDoor> doorIndex;

        private void BuildIndex()
        {
            if (nodeIndex != null) return;
            nodeIndex = new Dictionary<string, LayoutNode>();
            foreach (var n in nodes) nodeIndex[n.id] = n;
            doorIndex = new Dictionary<string, LayoutDoor>();
            foreach (var d in doors) doorIndex[d.id] = d;
        }

        public LayoutNode Node(string id)
        {
            BuildIndex();
            LayoutNode n;
            return id != null && nodeIndex.TryGetValue(id, out n) ? n : null;
        }

        public LayoutDoor Door(string id)
        {
            BuildIndex();
            LayoutDoor d;
            return id != null && doorIndex.TryGetValue(id, out d) ? d : null;
        }

        public LayoutEdge EdgeBetween(string a, string b)
        {
            foreach (var e in edges)
            {
                if ((e.a == a && e.b == b) || (e.a == b && e.b == a)) return e;
            }
            return null;
        }

        public List<string> Neighbours(string a)
        {
            var result = new List<string>();
            foreach (var e in edges)
            {
                if (e.a == a) result.Add(e.b);
                else if (e.b == a) result.Add(e.a);
            }
            return result;
        }

        public string WrongBranchZone(string node)
        {
            if (zones == null) return "";
            foreach (var z in zones)
            {
                if (z.type != "wrong_branch" || z.nodes == null) continue;
                if (Array.IndexOf(z.nodes, node) >= 0) return z.id;
            }
            return "";
        }

        public bool IsDecisionNode(string node)
        {
            return decision_nodes != null && Array.IndexOf(decision_nodes, node) >= 0;
        }

        public static bool Contains(string[] list, string value)
        {
            return list != null && Array.IndexOf(list, value) >= 0;
        }

        /// <summary>Throws if any reference in the layout points to something that does not exist.</summary>
        public void Validate()
        {
            if (nodes == null || nodes.Length == 0) throw new InvalidOperationException("layout has no nodes");
            nodeIndex = null;
            BuildIndex();
            if (Node(start_node) == null) throw new InvalidOperationException("unknown start_node " + start_node);
            if (Node(assembly_node) == null) throw new InvalidOperationException("unknown assembly_node " + assembly_node);
            foreach (var e in edges)
            {
                if (Node(e.a) == null || Node(e.b) == null) throw new InvalidOperationException("edge with unknown node " + e.Id);
                if (e.HasDoor && Door(e.door) == null) throw new InvalidOperationException("edge " + e.Id + " uses unknown door " + e.door);
            }
            foreach (var d in doors)
            {
                if (d.nodes == null) throw new InvalidOperationException("door " + d.id + " has no nodes");
                foreach (var n in d.nodes)
                    if (Node(n) == null) throw new InvalidOperationException("door " + d.id + " lists unknown node " + n);
            }
            if (zones != null)
                foreach (var z in zones)
                    foreach (var n in z.nodes)
                        if (Node(n) == null) throw new InvalidOperationException("zone " + z.id + " lists unknown node " + n);
            if (decision_nodes != null)
                foreach (var n in decision_nodes)
                    if (Node(n) == null) throw new InvalidOperationException("unknown decision node " + n);
        }
    }
}
