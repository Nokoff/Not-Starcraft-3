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

        bool rightDown;

        bool leftDown;
        Vector2 dragStart;
        Entity lastClicked;
        float lastClickTime;
        int lastGroupKey = -1;
        float lastGroupTime;

        Transform marker, hover, rallyMarker;
        RingTint markerTint, hoverTint;
        LineRenderer rallyLine;
        float markerTimer, markerSize;
        Color markerColor;

        public IReadOnlyList<Entity> Selected => selected;
        public bool AttackMode { get; private set; }
        int PlayerTeam => GameManager.Instance ? GameManager.Instance.PlayerTeam : 0;

        void Awake()
        {
            if (!cam) cam = Camera.main;
        }

        void Start()
        {
            var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
            marker = Decal("Command Marker", cfg, out markerTint);
            hover = Decal("Hover Ring", cfg, out hoverTint);
            hoverTint.Color = new Color(1f, 1f, 1f, 0.35f);
            rallyMarker = Decal("Rally Marker", cfg, out var rallyTint);
            rallyTint.Color = new Color(0.45f, 1f, 0.55f, 0.9f);
            rallyMarker.localScale = Vector3.one * 1.3f;

            rallyLine = new GameObject("Rally Line").AddComponent<LineRenderer>();
            rallyLine.sharedMaterial = cfg ? cfg.tracerMaterial : null;
            rallyLine.startColor = rallyLine.endColor = new Color(0.45f, 1f, 0.55f, 0.6f);
            rallyLine.startWidth = rallyLine.endWidth = 0.08f;
            rallyLine.positionCount = 2;
            rallyLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rallyLine.gameObject.SetActive(false);
        }

        static Transform Decal(string name, GameConfig cfg, out RingTint tint)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            GameUtil.RemoveCollider(go);
            go.name = name;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (cfg && cfg.ringMaterial) r.sharedMaterial = cfg.ringMaterial;
            tint = go.AddComponent<RingTint>();
            go.SetActive(false);
            return go.transform;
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
            for (int i = selected.Count - 1; i >= 0; i--)
                if (!selected[i] || !selected[i].IsAlive || selected[i].HiddenByFog)
                {
                    if (selected[i]) selected[i].SetSelected(false);
                    selected.RemoveAt(i);
                }
            UpdateMarker();
            UpdateRallyDisplay();
            if (GameManager.Instance && GameManager.Instance.Paused) return;

            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse == null || kb == null || !cam) return;

            HandleKeys(kb);

            Vector2 mp = mouse.position.ReadValue();
            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            UpdateHover(mp, overUI);
            bool shift = kb.shiftKey.isPressed;

            if (Placing)
            {
                rightDown = false;
                UpdatePlacement(mp, overUI);
                if (mouse.leftButton.wasPressedThisFrame && !overUI) ConfirmPlacement(shift);
                if (mouse.rightButton.wasPressedThisFrame) CancelPlacement();
                return;
            }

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

            // Commands fire on release, so a right-drag can pan the camera instead.
            if (mouse.rightButton.wasPressedThisFrame && !overUI) rightDown = true;
            if (rightDown && mouse.rightButton.wasReleasedThisFrame)
            {
                rightDown = false;
                bool dragged = cameraRig && cameraRig.RightDragged;
                if (!dragged && !overUI)
                {
                    if (AttackMode) AttackMode = false;
                    else IssueSmartCommand(mp);
                }
            }
            if (!mouse.rightButton.isPressed && !mouse.rightButton.wasReleasedThisFrame) rightDown = false;
        }

        // ---------- Building placement ----------

        BuildingData placing;
        Transform ghost;
        RingTint ghostTint;
        Vector3 ghostPos;
        PlaceResult ghostResult;

        public bool Placing => placing;
        public BuildingData PlacingType => placing;

        /// <summary>Start placing a building with the selected workers. Returns why not, if it can't start.</summary>
        public PlaceResult BeginPlacement(BuildingData type)
        {
            if (!type) return PlaceResult.Blocked;
            var afford = Construction.CanAfford(type, PlayerTeam);
            if (afford != PlaceResult.Ok) return afford;
            AttackMode = false;
            placing = type;
            if (!ghost)
            {
                var cfg = GameManager.Instance.Config;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                GameUtil.RemoveCollider(go);
                go.name = "Placement Ghost";
                var r = go.GetComponent<Renderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (cfg.ghostMaterial) r.sharedMaterial = cfg.ghostMaterial;
                ghostTint = go.AddComponent<RingTint>();
                ghost = go.transform;
            }
            ghost.localScale = type.size;
            ghost.gameObject.SetActive(true);
            return PlaceResult.Ok;
        }

        public void CancelPlacement()
        {
            placing = null;
            if (ghost) ghost.gameObject.SetActive(false);
        }

        void UpdatePlacement(Vector2 mp, bool overUI)
        {
            if (!Raycast(mp, out _, out _, out var ground)) return;
            ghostPos = Construction.Snap(ground);
            // Even-sized footprints sit on whole metres, odd ones on half metres, so edges line up.
            if (Mathf.RoundToInt(placing.size.x) % 2 == 1) ghostPos.x += 0.5f;
            if (Mathf.RoundToInt(placing.size.z) % 2 == 1) ghostPos.z += 0.5f;
            ghostResult = overUI ? PlaceResult.Blocked : Construction.CheckSite(placing, ghostPos, Quaternion.identity, PlayerTeam);
            ghost.position = ghostPos + Vector3.up * (placing.size.y * 0.5f);
            ghostTint.Color = ghostResult == PlaceResult.Ok ? new Color(0.4f, 1f, 0.5f, 0.35f) : new Color(1f, 0.3f, 0.25f, 0.4f);
        }

        void ConfirmPlacement(bool keepPlacing)
        {
            Unit builder = null;
            float best = float.MaxValue;
            foreach (var u in OwnUnits())
            {
                if (!u.IsWorker) continue;
                float d = GameUtil.FlatDistance(u.transform.position, ghostPos);
                // Prefer a worker that isn't already building something.
                if (u.Order == UnitOrder.Build) d += 1000f;
                if (d < best) { best = d; builder = u; }
            }
            if (!builder) { CancelPlacement(); return; }

            var b = Construction.PlaceFoundation(placing, PlayerTeam, ghostPos, Quaternion.identity, builder, out var result);
            if (!b)
            {
                SoundFX.Play(Sfx.Error, 0.7f);
                PlacementFailed?.Invoke(result);
                if (result != PlaceResult.Blocked && result != PlaceResult.OutOfBounds) CancelPlacement();
                return;
            }
            SoundFX.Play(Sfx.Command, 0.8f);
            if (!keepPlacing || Construction.CanAfford(placing, PlayerTeam) != PlaceResult.Ok) CancelPlacement();
        }

        /// <summary>Raised when a placement click fails, so the HUD can say why.</summary>
        public event System.Action<PlaceResult> PlacementFailed;

        // ---------- Keys ----------

        void HandleKeys(Keyboard kb)
        {
            if (kb.escapeKey.wasPressedThisFrame) { AttackMode = false; CancelPlacement(); }
            if (Placing) return;
            if (kb.aKey.wasPressedThisFrame && HasOwnUnits(true)) AttackMode = true;
            if (kb.sKey.wasPressedThisFrame)
                foreach (var u in OwnUnits()) u.CommandStop();
            if (kb.f1Key.wasPressedThisFrame) SelectIdleWorkers();
            if (kb.spaceKey.wasPressedThisFrame && cameraRig && GameManager.Instance && GameManager.Instance.LastAlertPosition is Vector3 alert)
                cameraRig.FocusOn(alert);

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
            ClickSelectInner(mp, shift);
            PlaySelectSound();
        }

        void PlaySelectSound()
        {
            foreach (var e in selected)
                if (e.Team == PlayerTeam) { SoundFX.Play(Sfx.Select); return; }
        }

        /// <summary>Select every idle worker; press again to cycle the camera through them.</summary>
        public void SelectIdleWorkers()
        {
            var idle = new List<Entity>();
            foreach (var e in Entity.All)
                if (e is Unit u && u.Team == PlayerTeam && u.IsWorker && u.Order == UnitOrder.Idle) idle.Add(u);
            if (idle.Count == 0) { SoundFX.Play(Sfx.Error, 0.6f); return; }
            SetSelection(idle);
            SoundFX.Play(Sfx.Select);
            if (cameraRig) cameraRig.FocusOn(idle[idleCycle++ % idle.Count].transform.position);
        }

        int idleCycle;

        public int IdleWorkerCount
        {
            get
            {
                int n = 0;
                foreach (var e in Entity.All)
                    if (e is Unit u && u.Team == PlayerTeam && u.IsWorker && u.Order == UnitOrder.Idle) n++;
                return n;
            }
        }

        void ClickSelectInner(Vector2 mp, bool shift)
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
            if (pick.Count > 0) PlaySelectSound();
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

            if (entity is Building site && site.Team == PlayerTeam && !site.IsConstructed)
            {
                // Right-clicking a foundation sends workers to help build it.
                var others = new List<Unit>();
                foreach (var u in units)
                    if (u.IsWorker) u.CommandBuild(site);
                    else others.Add(u);
                MoveInFormation(others, ground, false);
                ShowMarker(site.transform.position, false, site.Radius * 2.2f);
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

        /// <summary>Minimap right-click (or left-click in attack-move mode): send the selection to a map point.</summary>
        public void CommandToPoint(Vector3 point)
        {
            var units = OwnUnits();
            bool attack = AttackMode;
            AttackMode = false;
            if (units.Count == 0)
            {
                bool any = false;
                foreach (var e in selected)
                    if (e is Building b && b.Team == PlayerTeam) { b.SetRally(point); any = true; }
                if (any) SoundFX.Play(Sfx.Command, 0.6f);
                return;
            }
            MoveInFormation(units, GameUtil.SnapToNavMesh(point), attack);
            ShowMarker(point, attack, 1.2f);
            SoundFX.Play(Sfx.Command, 0.6f);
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
                if (entity && (!entity.IsAlive || entity.HiddenByFog)) entity = null;
                node = hit.collider.GetComponentInParent<ResourceNode>();
                groundPoint = hit.point;
                any = true;
            }
            if (GameUtil.GroundRaycast(ray, out var ground))
            {
                groundPoint = ground;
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

        const float MarkerTime = 0.5f;

        void ShowMarker(Vector3 pos, bool hostile, float size)
        {
            if (!marker) return;
            var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
            markerColor = cfg ? cfg.SelectionColor(hostile ? 1 : 0) : Color.green;
            marker.position = new Vector3(pos.x, 0.07f, pos.z);
            markerSize = Mathf.Max(1.2f, size);
            marker.gameObject.SetActive(true);
            markerTimer = MarkerTime;
            SoundFX.Play(Sfx.Command, 0.8f);
            UpdateMarker();
        }

        // The marker shrinks onto the target and fades, like a click ripple played backwards.
        void UpdateMarker()
        {
            if (!marker || markerTimer <= 0f) return;
            markerTimer -= Time.unscaledDeltaTime;
            float k = 1f - Mathf.Clamp01(markerTimer / MarkerTime);
            float size = markerSize * Mathf.Lerp(1.8f, 0.9f, Mathf.Sqrt(k));
            marker.localScale = new Vector3(size, size, 1f);
            var c = markerColor;
            c.a = 1f - k * k;
            markerTint.Color = c;
            if (markerTimer <= 0f) marker.gameObject.SetActive(false);
        }

        void UpdateHover(Vector2 mp, bool overUI)
        {
            if (!hover) return;
            Entity e = null;
            if (!overUI) Raycast(mp, out e, out _, out _);
            bool show = e && !selected.Contains(e);
            hover.gameObject.SetActive(show);
            if (!show) return;
            float size = e is Building ? e.Radius * 3f : Mathf.Max(1.2f, e.Radius * 2.8f);
            hover.position = new Vector3(e.transform.position.x, 0.06f, e.transform.position.z);
            hover.localScale = new Vector3(size, size, 1f);
            hoverTint.Color = e.Team == PlayerTeam ? new Color(1f, 1f, 1f, 0.35f) : new Color(1f, 0.4f, 0.3f, 0.45f);
        }

        void UpdateRallyDisplay()
        {
            if (!rallyMarker) return;
            var b = PrimaryOwnBuilding;
            bool show = b && b.HasRally;
            rallyMarker.gameObject.SetActive(show);
            rallyLine.gameObject.SetActive(show);
            if (!show) return;
            var p = b.RallyPoint;
            rallyMarker.position = new Vector3(p.x, 0.08f, p.z);
            rallyLine.SetPosition(0, b.transform.position + Vector3.up * 0.15f);
            rallyLine.SetPosition(1, new Vector3(p.x, 0.15f, p.z));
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
