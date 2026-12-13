using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace OpenSC3
{
    /// <summary>
    /// Mouse and keyboard control of the player's army: click and box selection, smart right-click
    /// (move / attack / gather / rally), attack-move, stop and control groups.
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        const float DragThreshold = 6f;
        const float DoubleClickTime = 0.3f;

        [SerializeField] Camera cam;
        [SerializeField] RTSCameraController cameraRig;

        readonly List<Entity> selected = new();
        readonly List<Entity>[] groups = new List<Entity>[10];
        static readonly Key[] GroupKeys =
            { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };

        bool leftDown;
        Vector2 dragStart;
        Entity lastClicked;
        float lastClickTime;
        int lastGroupKey = -1;
        float lastGroupTime;

        Transform marker;
        Renderer markerRenderer;
        float markerTimer;

        public IReadOnlyList<Entity> Selected => selected;
        public bool AttackMode { get; private set; }
        int PlayerTeam => GameManager.Instance ? GameManager.Instance.PlayerTeam : 0;

        void Awake()
        {
            if (!cam) cam = Camera.main;
            var m = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            GameUtil.RemoveCollider(m);
            m.name = "Command Marker";
            marker = m.transform;
            markerRenderer = m.GetComponent<Renderer>();
            markerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m.SetActive(false);
        }

        public bool IsSelected(Entity e) => selected.Contains(e);

        /// <summary>The first selected building the player owns, if any.</summary>
        public Building PrimaryOwnBuilding
        {
            get
            {
                foreach (var e in selected)
                    if (e is Building b && b.Team == PlayerTeam && b.IsAlive) return b;
                return null;
            }
        }

        void Update()
        {
            selected.RemoveAll(e => !e || !e.IsAlive);
            UpdateMarker();

            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse == null || kb == null || !cam) return;

            HandleKeys(kb);

            Vector2 mp = mouse.position.ReadValue();
            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            bool shift = kb.shiftKey.isPressed;

            if (mouse.leftButton.wasPressedThisFrame && !overUI)
            {
                if (AttackMode)
                {
                    IssueAttackMove(mp);
                    if (!shift) AttackMode = false;
                }
                else
                {
                    leftDown = true;
                    dragStart = mp;
                }
            }

            if (leftDown && mouse.leftButton.wasReleasedThisFrame)
            {
                leftDown = false;
                if ((mp - dragStart).magnitude > DragThreshold) BoxSelect(dragStart, mp, shift);
                else ClickSelect(mp, shift);
            }

            if (mouse.rightButton.wasPressedThisFrame && !overUI)
            {
                if (AttackMode) AttackMode = false;
                else IssueSmartCommand(mp);
            }
        }

        // ---------- Keys ----------

        void HandleKeys(Keyboard kb)
        {
            if (kb.escapeKey.wasPressedThisFrame) AttackMode = false;
            if (kb.aKey.wasPressedThisFrame && HasOwnUnits(true)) AttackMode = true;
            if (kb.sKey.wasPressedThisFrame)
                foreach (var u in OwnUnits()) u.CommandStop();

            bool ctrl = kb.ctrlKey.isPressed;
            for (int i = 0; i < GroupKeys.Length; i++)
            {
                if (!kb[GroupKeys[i]].wasPressedThisFrame) continue;
                if (ctrl)
                {
                    groups[i] = new List<Entity>(selected.FindAll(e => e.Team == PlayerTeam));
                }
                else if (groups[i] != null)
                {
                    groups[i].RemoveAll(e => !e || !e.IsAlive);
                    if (groups[i].Count == 0) continue;
                    bool doubleTap = lastGroupKey == i && Time.unscaledTime - lastGroupTime < DoubleClickTime;
                    SetSelection(groups[i]);
                    if (doubleTap && cameraRig) cameraRig.FocusOn(Centroid(groups[i]));
                    lastGroupKey = i;
                    lastGroupTime = Time.unscaledTime;
                }
            }
        }

        // ---------- Selection ----------

        void ClickSelect(Vector2 mp, bool shift)
        {
            Raycast(mp, out var entity, out _, out _);

            bool doubleClick = entity && entity == lastClicked && Time.unscaledTime - lastClickTime < DoubleClickTime;
            lastClicked = entity;
            lastClickTime = Time.unscaledTime;

            if (doubleClick && entity is Unit clickedUnit && entity.Team == PlayerTeam)
            {
                // Select every unit of this type on screen.
                if (!shift) ClearSelection();
                foreach (var e in Entity.All)
                    if (e is Unit u && u.Team == PlayerTeam && u.Data == clickedUnit.Data && OnScreen(u.transform.position))
                        Add(u);
                return;
            }

            bool own = entity && entity.Team == PlayerTeam;
            if (!shift || !own || (selected.Count > 0 && selected[0].Team != PlayerTeam)) ClearSelection();
            if (!entity) return;

            if (shift && own && selected.Contains(entity)) Remove(entity);
            else Add(entity);
        }

        void BoxSelect(Vector2 a, Vector2 b, bool shift)
        {
            var rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            var units = new List<Entity>();
            var buildings = new List<Entity>();
            foreach (var e in Entity.All)
            {
                if (e.Team != PlayerTeam || !e.IsAlive) continue;
                var sp = cam.WorldToScreenPoint(e.transform.position);
                if (sp.z < 0f || !rect.Contains(sp)) continue;
                (e is Unit ? units : buildings).Add(e);
            }

            var pick = units.Count > 0 ? units : buildings;
            if (!shift || (selected.Count > 0 && selected[0].Team != PlayerTeam)) ClearSelection();
            foreach (var e in pick) Add(e);
        }

        void SetSelection(List<Entity> list)
        {
            ClearSelection();
            foreach (var e in list) Add(e);
        }

        void Add(Entity e)
        {
            if (!e || selected.Contains(e)) return;
            selected.Add(e);
            e.SetSelected(true);
        }

        void Remove(Entity e)
        {
            selected.Remove(e);
            if (e) e.SetSelected(false);
        }

        public void ClearSelection()
        {
            foreach (var e in selected) if (e) e.SetSelected(false);
            selected.Clear();
        }

        // ---------- Commands ----------

        void IssueSmartCommand(Vector2 mp)
        {
            var units = OwnUnits();
            var buildings = new List<Building>();
            foreach (var e in selected) if (e is Building b && b.Team == PlayerTeam) buildings.Add(b);
            if (units.Count == 0 && buildings.Count == 0) return;

            if (!Raycast(mp, out var entity, out var node, out var ground)) return;

            if (entity && entity.Team != PlayerTeam)
            {
                foreach (var u in units)
                    if (u.CanAttack) u.CommandAttack(entity);
                    else u.CommandMove(entity.ClosestPoint(u.transform.position));
                foreach (var b in buildings) b.SetRally(ground);
                ShowMarker(entity.transform.position, true, entity.Radius * 2.4f);
                return;
            }

            if (node)
            {
                var others = new List<Unit>();
                foreach (var u in units)
                    if (u.IsWorker) u.CommandGather(node);
                    else others.Add(u);
                MoveInFormation(others, node.transform.position, false);
                foreach (var b in buildings) b.SetRally(node.transform.position);
                ShowMarker(node.transform.position, false, 2.6f);
                return;
            }

            if (entity is Building own && own.Data.isDropOff)
            {
                var others = new List<Unit>();
                foreach (var u in units)
                    if (u.IsWorker && u.Carried > 0) u.CommandReturnCargo(own);
                    else others.Add(u);
                MoveInFormation(others, ground, false);
                ShowMarker(ground, false, 1.2f);
                return;
            }

            MoveInFormation(units, ground, false);
            foreach (var b in buildings) b.SetRally(ground);
            ShowMarker(ground, false, 1.2f);
        }

        void IssueAttackMove(Vector2 mp)
        {
            if (!Raycast(mp, out var entity, out _, out var ground)) return;
            var units = OwnUnits();
            if (entity && entity.Team != PlayerTeam)
            {
                foreach (var u in units) u.CommandAttack(entity);
                ShowMarker(entity.transform.position, true, entity.Radius * 2.4f);
                return;
            }
            MoveInFormation(units, ground, true);
            ShowMarker(ground, true, 1.2f);
        }

        static void MoveInFormation(List<Unit> units, Vector3 point, bool attackMove)
        {
            if (units.Count == 0) return;
            var centroid = Vector3.zero;
            foreach (var u in units) centroid += u.transform.position;
            centroid /= units.Count;

            var fwd = GameUtil.Flat(point - centroid);
            fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, fwd);
            int cols = Mathf.CeilToInt(Mathf.Sqrt(units.Count));
            const float spacing = 1.3f;

            // Sort so the units nearest the right edge take the right-hand slots: fewer crossing paths.
            units.Sort((a, b) => Vector3.Dot(a.transform.position, right).CompareTo(Vector3.Dot(b.transform.position, right)));
            for (int i = 0; i < units.Count; i++)
            {
                int row = i / cols, col = i % cols;
                int inRow = Mathf.Min(cols, units.Count - row * cols);
                var offset = right * ((col - (inRow - 1) * 0.5f) * spacing) - fwd * (row * spacing);
                var dest = units.Count == 1 ? point : point + offset;
                if (attackMove) units[i].CommandAttackMove(dest);
                else units[i].CommandMove(dest);
            }
        }

        // ---------- Helpers ----------

        List<Unit> OwnUnits()
        {
            var list = new List<Unit>();
            foreach (var e in selected)
                if (e is Unit u && u.Team == PlayerTeam && u.IsAlive) list.Add(u);
            return list;
        }

        bool HasOwnUnits(bool mustAttack)
        {
            foreach (var u in OwnUnits())
                if (!mustAttack || u.CanAttack) return true;
            return false;
        }

        bool Raycast(Vector2 mp, out Entity entity, out ResourceNode node, out Vector3 groundPoint)
        {
            entity = null;
            node = null;
            groundPoint = default;
            var ray = cam.ScreenPointToRay(mp);
            bool any = false;
            if (Physics.Raycast(ray, out var hit, 2000f))
            {
                entity = hit.collider.GetComponentInParent<Entity>();
                if (entity && !entity.IsAlive) entity = null;
                node = hit.collider.GetComponentInParent<ResourceNode>();
                groundPoint = hit.point;
                any = true;
            }
            if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter))
            {
                groundPoint = ray.GetPoint(enter);
                any = true;
            }
            return any;
        }

        bool OnScreen(Vector3 world)
        {
            var sp = cam.WorldToScreenPoint(world);
            return sp.z > 0f && sp.x >= 0 && sp.y >= 0 && sp.x <= Screen.width && sp.y <= Screen.height;
        }

        static Vector3 Centroid(List<Entity> list)
        {
            var c = Vector3.zero;
            foreach (var e in list) c += e.transform.position;
            return c / Mathf.Max(1, list.Count);
        }

        void ShowMarker(Vector3 pos, bool hostile, float size)
        {
            var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
            if (cfg) markerRenderer.sharedMaterial = cfg.SelectionMaterial(hostile ? 1 : 0);
            marker.position = new Vector3(pos.x, 0.05f, pos.z);
            marker.localScale = new Vector3(size, 0.01f, size);
            marker.gameObject.SetActive(true);
            markerTimer = 0.45f;
        }

        void UpdateMarker()
        {
            if (markerTimer <= 0f) return;
            markerTimer -= Time.unscaledDeltaTime;
            float s = marker.localScale.x * (1f - Time.unscaledDeltaTime * 2.5f);
            marker.localScale = new Vector3(s, 0.01f, s);
            if (markerTimer <= 0f) marker.gameObject.SetActive(false);
        }

        void OnGUI()
        {
            var mouse = Mouse.current;
            if (!leftDown || mouse == null) return;
            Vector2 mp = mouse.position.ReadValue();
            if ((mp - dragStart).magnitude <= DragThreshold) return;

            var rect = Rect.MinMaxRect(Mathf.Min(dragStart.x, mp.x), Screen.height - Mathf.Max(dragStart.y, mp.y),
                                       Mathf.Max(dragStart.x, mp.x), Screen.height - Mathf.Min(dragStart.y, mp.y));
            var tex = Texture2D.whiteTexture;
            GUI.color = new Color(0.45f, 1f, 0.5f, 0.12f);
            GUI.DrawTexture(rect, tex);
            GUI.color = new Color(0.45f, 1f, 0.5f, 0.9f);
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, rect.width, 1), tex);
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - 1, rect.width, 1), tex);
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, 1, rect.height), tex);
            GUI.DrawTexture(new Rect(rect.xMax - 1, rect.yMin, 1, rect.height), tex);
            GUI.color = Color.white;
        }
    }
}
