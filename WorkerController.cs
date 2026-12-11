using System.Collections.Generic;
using System.Linq;
using Godot;

// Player controller for the human worker (CharacterBody3D).
// Moves with WASD relative to camera, has capsule collision, squishy deformation on contact,
// and bone-based leg kick on left mouse button using Armature bone nodes.
public partial class WorkerController : CharacterBody3D
{
	[Export] public float MoveSpeed { get; set; } = 5.0f;
	[Export] public float TurnSpeed { get; set; } = 5.0f;
	[Export] public float SquishAmount { get; set; } = 0.3f;
	[Export] public float SquishRecoverySpeed { get; set; } = 8.0f;

	// Kick properties
	[Export] public float KickForce { get; set; } = 15.0f;
	[Export] public float KickRange { get; set; } = 1.5f;
	[Export] public float KickCooldown { get; set; } = 0.5f;
	[Export] public float KickDuration { get; set; } = 0.5f;
	[Export] public float KickThighAngle { get; set; } = 1.0f;   // radians ~57 deg — forward kick, not downward
	[Export] public float KickShinAngle { get; set; } = 0.4f;     // radians ~23 deg — slight knee bend, mostly straight leg

	// Sit animation properties
	[Export] public float SitDuration { get; set; } = 0.6f;       // time to sit down / stand up
	[Export] public float SitThighAngle { get; set; } = 1.2f;     // radians ~69 deg — thighs forward when sitting
	[Export] public float SitShinAngle { get; set; } = 1.0f;      // radians ~57 deg — shins bend back when sitting
	[Export] public float SitTorsoAngle { get; set; } = 0.6f;     // radians ~34 deg — torso leans forward when sitting

	// Bone names for left leg - set these in the Inspector to match your skeleton
	[Export] public string LeftThighBoneName { get; set; } = "mixamorig_LeftUpLeg";
	[Export] public string LeftShinBoneName { get; set; } = "mixamorig_LeftLeg";
	[Export] public string LeftFootBoneName { get; set; } = "mixamorig_LeftFoot";

	// Bone names for right leg - alternating walk gait
	[Export] public string RightThighBoneName { get; set; } = "mixamorig_RightUpLeg";
	[Export] public string RightShinBoneName { get; set; } = "mixamorig_RightLeg";
	[Export] public string RightFootBoneName { get; set; } = "mixamorig_RightFoot";

	// Walk leg animation — alternating gait, one leg forward at a time
	[Export] public float WalkLegAngle { get; set; } = 0.5f;    // radians ~29 deg — leg lift when walking
	[Export] public float WalkLegSpeed { get; set; } = 8.0f;    // leg cycle speed

	// Strafe leg animation — step legs out to the side when moving left/right
	[Export] public float StrafeLegAngle { get; set; } = 0.4f;  // radians ~23 deg — leg steps sideways

	// Body lean forward when walking
	[Export] public float BodyLeanAmount { get; set; } = 0.3f;  // radians ~17 deg forward lean
	[Export] public float BodyLeanSpeed { get; set; } = 8.0f;   // lean interpolation speed

	// Bone names for arms - subtle swing while walking
	[Export] public string RightShoulderBoneName { get; set; } = "mixamorig_RightShoulder";
	[Export] public string RightArmBoneName { get; set; } = "mixamorig_RightArm";
	[Export] public string LeftShoulderBoneName { get; set; } = "mixamorig_LeftShoulder";
	[Export] public string LeftArmBoneName { get; set; } = "mixamorig_LeftArm";

	// Arm swing while walking (radians) — subtle natural movement
	[Export] public float ArmSwingAngle { get; set; } = 0.3f;   // ~17 degrees
	[Export] public float ArmSwingSpeed { get; set; } = 6.0f;

	// Base downward rotation so arms hang vertically instead of sticking out horizontally like bird wings
	[Export] public float RightArmHangDownAngle { get; set; } = -1.57f;  // -90 deg, right arm hangs down
	[Export] public float LeftArmHangDownAngle { get; set; } = 1.57f;   // +90 deg, left arm hangs down (mirrored)
	[Export] public Vector3 ArmHangDownAxis { get; set; } = new Vector3(0, 0, -1);  // axis to rotate around to bring arm down

	// Kick rotation axis (in local bone space)
	[Export] public Vector3 ThighRotationAxis { get; set; } = new Vector3(1, 0, 0);
	[Export] public Vector3 ShinRotationAxis { get; set; } = new Vector3(1, 0, 0);
	[Export] public float KickDirectionMultiplier { get; set; } = -1.0f;

	private Camera3D? _camera;
	private MeshInstance3D? _mesh;
	private Node3D? _armature;
	private Skeleton3D? _skeleton;
	private int _leftThighBoneIdx = -1;
	private int _leftShinBoneIdx = -1;
	private int _leftFootBoneIdx = -1;
	private int _rightThighBoneIdx = -1;
	private int _rightShinBoneIdx = -1;
	private int _rightFootBoneIdx = -1;
	private int _rightShoulderIdx = -1;
	private int _rightArmIdx = -1;
	private int _leftShoulderIdx = -1;
	private int _leftArmIdx = -1;

	// Collision shapes for every bone, animated to follow bone poses each frame
	private Dictionary<int, CollisionShape3D> _boneCollisions = new();

	private ArrayMesh? _arrayMesh;
	private Vector3[]? _originalVerts;
	private Vector3[]? _currentVerts;
	private float[]? _vertexOffsets;

	// Kick state
	private bool _isKicking = false;
	private float _kickTimer = 0f;
	private float _kickCooldownTimer = 0f;
	private float _kickAnimTimer = 0f;
	private bool _kickHitRegistered = false;

	// Sit state
	private bool _isSitting = false;     // true only when fully seated
	private float _sitTimer = 0f;        // animation timer
	private bool _sitAnimDown = false;   // true = animating to sit, false = animating to stand
	private bool _sitAnimating = false;  // true while sit/stand animation is in progress
	private bool _sitInputHandled = false;

	private float _walkTimer = 0f;

	public WorkerController()
	{
		GD.Print("[Worker] Constructor called!");
	}

	public override void _EnterTree()
	{
		GD.Print("[Worker] _EnterTree() called!");
		base._EnterTree();
	}

	public override void _Ready()
	{
		GD.Print("[Worker] ########################################");
		GD.Print("[Worker] _READY CALLED - WorkerController is active!");
		GD.Print("[Worker] ########################################");
		_camera = GetTree().Root.FindChild("Camera3D", true, false) as Camera3D;

		CollisionLayer = 3;
		CollisionMask = 3;

		GD.Print("[Worker] About to load mannequin-man.glb");
		var scene = GD.Load<PackedScene>("res://mannequin-man.glb");
		GD.Print($"[Worker] Loaded scene: {scene != null}");
		if (scene == null)
		{
			GD.PrintErr("[Worker] FAILED to load mannequin-man.glb!");
			return;
		}

		var inst = scene.Instantiate<Node3D>();
		AddChild(inst);
		inst.Position = new Vector3(0, 0, 0);

		// Remove any CollisionShape3D nodes that come embedded in the GLB
		// (e.g. a leftover sphere collision above the head) — we create our own
		RemoveCollisionShapesFromNode(inst);

		GD.Print($"[Worker] Instantiated scene children count: {inst.GetChildCount()}");
		for (int i = 0; i < inst.GetChildCount(); i++)
		{
			var child = inst.GetChild(i);
			GD.Print($"[Worker] Child {i}: {child.GetType().Name} '{child.Name}'");
		}

		// Find Armature (Node3D that contains Skeleton3D)
		_armature = FindNodeByNameRecursive(inst, "Armature");
		if (_armature != null)
		{
			GD.Print($"[Worker] Found Armature: '{_armature.Name}'");
			PrintNodeTree(_armature, 0);

			// Find Skeleton3D under Armature
			_skeleton = FindNodeOfTypeRecursive<Skeleton3D>(_armature);
			if (_skeleton != null)
			{
				GD.Print($"[Worker] Found Skeleton3D: '{_skeleton.Name}', bone count: {_skeleton.GetBoneCount()}");
				for (int b = 0; b < _skeleton.GetBoneCount(); b++)
				{
					var boneName = _skeleton.GetBoneName(b);
					GD.Print($"[Worker]   Bone {b}: {boneName}");
				}

				// Find left leg bones by name pattern
				var allNames = new List<string>();
				for (int b = 0; b < _skeleton.GetBoneCount(); b++)
					allNames.Add(_skeleton.GetBoneName(b));

				var thighIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_leftupleg", "leftupleg", "mixamorig_leftthigh", "leftthigh",
					"mixamorig_left_up_leg", "left_up_leg", "mixamorig_leftup_leg", "leftup_leg",
					"mixamorig_l_upperleg", "l_upperleg", "mixamorig_lthigh", "lthigh",
					"mixamorig_leftleg", "leftleg"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, true, "thigh");
				_leftThighBoneIdx = thighIdx.HasValue ? thighIdx.Value : -1;
				var shinIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_leftleg", "leftleg", "mixamorig_leftshin", "leftshin",
					"mixamorig_left_shin", "left_shin", "mixamorig_left_lower_leg", "left_lower_leg",
					"mixamorig_l_lowerleg", "l_lowerleg", "mixamorig_lshin", "lshin",
					"mixamorig_leftcalf", "leftcalf"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, true, "shin");
				_leftShinBoneIdx = shinIdx.HasValue ? shinIdx.Value : -1;
				var footIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_leftfoot", "leftfoot", "mixamorig_left_foot", "left_foot",
					"mixamorig_lfoot", "lfoot", "mixamorig_lefttoe", "lefttoe"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, true, "foot");
				_leftFootBoneIdx = footIdx.HasValue ? footIdx.Value : -1;

				GD.Print($"[Worker] Left leg bone indices: thigh={_leftThighBoneIdx}, shin={_leftShinBoneIdx}, foot={_leftFootBoneIdx}");

				// Override with Inspector-set bone names if provided
				if (!string.IsNullOrEmpty(LeftThighBoneName))
				{
					var idx = allNames.IndexOf(LeftThighBoneName);
					if (idx >= 0) _leftThighBoneIdx = idx;
				}
				if (!string.IsNullOrEmpty(LeftShinBoneName))
				{
					var idx = allNames.IndexOf(LeftShinBoneName);
					if (idx >= 0) _leftShinBoneIdx = idx;
				}
				if (!string.IsNullOrEmpty(LeftFootBoneName))
				{
					var idx = allNames.IndexOf(LeftFootBoneName);
					if (idx >= 0) _leftFootBoneIdx = idx;
				}
				GD.Print($"[Worker] Final left leg bone indices: thigh={_leftThighBoneIdx}, shin={_leftShinBoneIdx}, foot={_leftFootBoneIdx}");

				// Right leg bone detection
				var rightThighIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_rightupleg", "rightupleg", "mixamorig_rightthigh", "rightthigh",
					"mixamorig_right_up_leg", "right_up_leg", "mixamorig_rightup_leg", "rightup_leg",
					"mixamorig_r_upperleg", "r_upperleg", "mixamorig_rthigh", "rthigh"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, false, "thigh");
				_rightThighBoneIdx = rightThighIdx.HasValue ? rightThighIdx.Value : -1;
				var rightShinIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_rightleg", "rightleg", "mixamorig_rightshin", "rightshin",
					"mixamorig_right_shin", "right_shin", "mixamorig_right_lower_leg", "right_lower_leg",
					"mixamorig_r_lowerleg", "r_lowerleg", "mixamorig_rshin", "rshin",
					"mixamorig_rightcalf", "rightcalf"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, false, "shin");
				_rightShinBoneIdx = rightShinIdx.HasValue ? rightShinIdx.Value : -1;
				var rightFootIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_rightfoot", "rightfoot", "mixamorig_right_foot", "right_foot",
					"mixamorig_rfoot", "rfoot", "mixamorig_righttoe", "righttoe"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, false, "foot");
				_rightFootBoneIdx = rightFootIdx.HasValue ? rightFootIdx.Value : -1;

				// Override with Inspector-set bone names if provided
				if (!string.IsNullOrEmpty(RightThighBoneName))
				{
					var idx = allNames.IndexOf(RightThighBoneName);
					if (idx >= 0) _rightThighBoneIdx = idx;
				}
				if (!string.IsNullOrEmpty(RightShinBoneName))
				{
					var idx = allNames.IndexOf(RightShinBoneName);
					if (idx >= 0) _rightShinBoneIdx = idx;
				}
				if (!string.IsNullOrEmpty(RightFootBoneName))
				{
					var idx = allNames.IndexOf(RightFootBoneName);
					if (idx >= 0) _rightFootBoneIdx = idx;
				}
				GD.Print($"[Worker] Right leg bone indices: thigh={_rightThighBoneIdx}, shin={_rightShinBoneIdx}, foot={_rightFootBoneIdx}");

				// Diagnostics: verify detected bone names match expected leg bones
				if (_skeleton != null)
				{
					var leftThighName = _leftThighBoneIdx >= 0 ? _skeleton.GetBoneName(_leftThighBoneIdx).ToString() : "NONE";
					var leftShinName = _leftShinBoneIdx >= 0 ? _skeleton.GetBoneName(_leftShinBoneIdx).ToString() : "NONE";
					var rightThighName = _rightThighBoneIdx >= 0 ? _skeleton.GetBoneName(_rightThighBoneIdx).ToString() : "NONE";
					var rightShinName = _rightShinBoneIdx >= 0 ? _skeleton.GetBoneName(_rightShinBoneIdx).ToString() : "NONE";
					GD.Print($"[Worker] Bone name check: L thigh='{leftThighName}' ({_leftThighBoneIdx}), L shin='{leftShinName}' ({_leftShinBoneIdx}), R thigh='{rightThighName}' ({_rightThighBoneIdx}), R shin='{rightShinName}' ({_rightShinBoneIdx})");
				}

				// Arm bone detection
				var rightShoulderIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_rightshoulder", "rightshoulder"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, false, "shoulder");
				_rightShoulderIdx = rightShoulderIdx.HasValue ? rightShoulderIdx.Value : -1;
				var rightArmIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_rightarm", "rightarm"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, false, "arm");
				_rightArmIdx = rightArmIdx.HasValue ? rightArmIdx.Value : -1;
				var leftShoulderIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_leftshoulder", "leftshoulder"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, true, "shoulder");
				_leftShoulderIdx = leftShoulderIdx.HasValue ? leftShoulderIdx.Value : -1;
				var leftArmIdx = FindBoneIndexByPattern(allNames, new[] {
					"mixamorig_leftarm", "leftarm"
				}) ?? FindBoneIndexByPosition(allNames, _skeleton, true, "arm");
				_leftArmIdx = leftArmIdx.HasValue ? leftArmIdx.Value : -1;

				// Override with Inspector-set bone names if provided
				if (!string.IsNullOrEmpty(RightShoulderBoneName))
				{
					var idx = allNames.IndexOf(RightShoulderBoneName);
					if (idx >= 0) _rightShoulderIdx = idx;
				}
				if (!string.IsNullOrEmpty(RightArmBoneName))
				{
					var idx = allNames.IndexOf(RightArmBoneName);
					if (idx >= 0) _rightArmIdx = idx;
				}
				if (!string.IsNullOrEmpty(LeftShoulderBoneName))
				{
					var idx = allNames.IndexOf(LeftShoulderBoneName);
					if (idx >= 0) _leftShoulderIdx = idx;
				}
				if (!string.IsNullOrEmpty(LeftArmBoneName))
				{
					var idx = allNames.IndexOf(LeftArmBoneName);
					if (idx >= 0) _leftArmIdx = idx;
				}
				GD.Print($"[Worker] Arm bone indices: R shoulder={_rightShoulderIdx}, R arm={_rightArmIdx}, L shoulder={_leftShoulderIdx}, L arm={_leftArmIdx}");

				// Apply hang-down pose to arm bones initially so hands hang from shoulders, not body center
				var rightHangDown = new Quaternion(ArmHangDownAxis, RightArmHangDownAngle);
				var leftHangDown = new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle);
				if (_rightArmIdx >= 0) _skeleton.SetBonePoseRotation(_rightArmIdx, rightHangDown);
				if (_leftArmIdx >= 0) _skeleton.SetBonePoseRotation(_leftArmIdx, leftHangDown);
			}
			else
			{
				GD.PrintErr("[Worker] No Skeleton3D found under Armature!");
			}
		}
		else
		{
			GD.PrintErr("[Worker] No Armature found in hierarchy!");
		}

		// Find the mesh for squish deformation.
		_mesh = FindMeshInstanceRecursive(inst);
		if (_mesh != null)
		{
			GD.Print($"[Worker] Found MeshInstance3D: '{_mesh.Name}' with mesh {_mesh.Mesh.GetType().Name}");
		}
		else
		{
			GD.PrintErr("[Worker] No MeshInstance3D found in entire hierarchy!");
		}

		if (_mesh != null && _mesh.Mesh is ArrayMesh am)
		{
			_arrayMesh = am;
			SetupVertexBuffers();
		}

		// Align visual mesh so its bottom sits exactly on y=0 (ground).
		if (_mesh != null && _mesh.Mesh != null)
		{
			var aabb = _mesh.Mesh.GetAabb();
			float bottomOffset = -aabb.Position.Y;
			_mesh.Position = new Vector3(_mesh.Position.X, bottomOffset, _mesh.Position.Z);

			// One capsule collision per bone — every body part collides independently
			// Simple capsules avoid complex convex hull issues that cause ground penetration.
			CreateBoneCollisions();
			GD.Print("[Worker] Bone collision shapes created for all skeleton bones");

			// Second pass: remove any remaining CollisionShape3D not in our bone dictionary
			// (catches rogue shapes embedded in the GLB that the first pass may have missed)
			RemoveRogueCollisionShapes();
		}
	}

	// Removes any CollisionShape3D under this Worker that is not one of our bone capsules.
	private void RemoveRogueCollisionShapes()
	{
		var toRemove = new List<CollisionShape3D>();
		CollectCollisionShapesUnder(this, toRemove);
		GD.Print($"[Worker] Found {toRemove.Count} total CollisionShape3D nodes under Worker");
		foreach (var col in toRemove)
		{
			if (!_boneCollisions.ContainsValue(col))
			{
				GD.Print($"[Worker] Removed rogue CollisionShape3D: '{col.Name}' at {col.GlobalPosition}");
				col.QueueFree();
			}
			else
			{
				GD.Print($"[Worker] Kept bone capsule: '{col.Name}' at {col.GlobalPosition}");
			}
		}
	}

	private void CollectCollisionShapesUnder(Node node, List<CollisionShape3D> list)
	{
		foreach (var child in node.GetChildren())
		{
			if (child is CollisionShape3D cs)
				list.Add(cs);
			else
				CollectCollisionShapesUnder(child, list);
		}
	}

	// Computes a bone's animated transform (position + rotation) in WorkerController local space each frame.
	private Transform3D ComputeBoneAnimatedLocalTransform(Skeleton3D skeleton, int boneIdx)
	{
		var boneGlobalPose = skeleton.GetBoneGlobalPose(boneIdx);
		var boneWorldTransform = skeleton.GlobalTransform * boneGlobalPose;
		// Convert bone world transform to WorkerController local space
		var localTransform = GlobalTransform.AffineInverse() * boneWorldTransform;
		return localTransform;
	}

	// Creates one capsule collision shape per bone in the skeleton.
	private void CreateBoneCollisions()
	{
		if (_skeleton == null) return;

		int boneCount = _skeleton.GetBoneCount();
		bool headCreated = false;
		for (int i = 0; i < boneCount; i++)
		{
			var boneName = _skeleton.GetBoneName(i).ToString();
			var lower = boneName.ToLower();

			// Only create ONE head capsule — skip duplicate head bones (e.g. head_end, head_top)
			if (lower.Contains("head"))
			{
				if (headCreated)
				{
					GD.Print($"[Worker] Skipping duplicate head bone: '{boneName}' (index {i})");
					continue;
				}
				headCreated = true;
				GD.Print($"[Worker] Creating head capsule for bone: '{boneName}' (index {i})");
			}

			var (radius, height) = GetCapsuleSizeForBone(boneName);
			var col = AddBoneCapsule(i, radius, height, boneName);
			if (col != null)
				_boneCollisions[i] = col;
		}
		GD.Print($"[Worker] Created {_boneCollisions.Count} bone collision shapes");
	}

	// Recursively removes any CollisionShape3D nodes embedded in the GLB
	// (e.g. a leftover sphere above the head) so only our custom bone capsules remain.
	private void RemoveCollisionShapesFromNode(Node node)
	{
		var toRemove = new List<Node>();
		foreach (var child in node.GetChildren())
		{
			if (child is CollisionShape3D)
				toRemove.Add(child);
			else
				RemoveCollisionShapesFromNode(child);
		}
		foreach (var n in toRemove)
		{
			GD.Print($"[Worker] Removed embedded CollisionShape3D: '{n.Name}'");
			n.QueueFree();
		}
	}

	private (float radius, float height) GetCapsuleSizeForBone(string boneName)
	{
		var lower = boneName.ToLower();
		if (lower.Contains("head")) return (0.12f, 0.3f);
		if (lower.Contains("neck")) return (0.10f, 0.25f);
		if (lower.Contains("spine")) return (0.16f, 0.4f);
		if (lower.Contains("hips")) return (0.18f, 0.5f);
		if (lower.Contains("shoulder")) return (0.08f, 0.2f);
		if (lower.Contains("thumb") || lower.Contains("finger")) return (0.04f, 0.15f);
		if (lower.Contains("hand")) return (0.07f, 0.25f);
		if (lower.Contains("arm")) return (0.08f, 0.35f);
		if (lower.Contains("thigh") || lower.Contains("upleg")) return (0.13f, 0.5f);
		if (lower.Contains("shin") || lower.Contains("leg") || lower.Contains("knee")) return (0.11f, 0.45f);
		if (lower.Contains("foot") || lower.Contains("toe")) return (0.10f, 0.1f);
		return (0.08f, 0.3f); // default
	}

	private CollisionShape3D? AddBoneCapsule(int boneIdx, float radius, float height, string name)
	{
		if (_skeleton == null || boneIdx < 0) return null;
		var localTransform = ComputeBoneAnimatedLocalTransform(_skeleton, boneIdx);
		// Head bone sits at neck joint — offset up along bone Y to center capsule on head mesh
		var origin = localTransform.Origin;
		if (name.ToLower().Contains("head"))
		{
			origin = localTransform.Origin + localTransform.Basis.Y * (height * 0.5f);
		}
		var capsule = new CollisionShape3D
		{
			Name = name,
			Shape = new CapsuleShape3D { Radius = radius, Height = height },
			Transform = new Transform3D(localTransform.Basis, origin)
		};
		AddChild(capsule);
		GD.Print($"[Worker] {name} capsule (bone {boneIdx}) added at {origin}");
		return capsule;
	}

	// Updates every bone collision shape to follow its animated bone pose each frame (position + rotation).
	private void UpdateBoneCollisions(float delta)
	{
		if (_skeleton == null || _boneCollisions.Count == 0) return;

		foreach (var kvp in _boneCollisions)
		{
			int boneIdx = kvp.Key;
			var capsule = kvp.Value;
			if (capsule == null || boneIdx < 0) continue;

			var boneName = _skeleton.GetBoneName(boneIdx).ToString();
			var (radius, height) = GetCapsuleSizeForBone(boneName);
			var localTransform = ComputeBoneAnimatedLocalTransform(_skeleton, boneIdx);
			// Head bone sits at neck joint — offset up along bone Y to center capsule on head mesh
			var origin = localTransform.Origin;
			if (boneName.ToLower().Contains("head"))
			{
				origin = localTransform.Origin + localTransform.Basis.Y * (height * 0.5f);
			}
			capsule.Transform = new Transform3D(localTransform.Basis, origin);
		}
	}

	private void PrintNodeTree(Node node, int depth)
	{
		var indent = new string(' ', depth * 2);
		GD.Print($"[Worker] {indent}{node.GetType().Name} '{node.Name}'");
		foreach (var child in node.GetChildren())
		{
			PrintNodeTree(child, depth + 1);
		}
	}

	private Node3D? FindNodeByNameRecursive(Node node, string name)
	{
		if (node.Name == name)
		{
			return node as Node3D;
		}
		foreach (var child in node.GetChildren())
		{
			var result = FindNodeByNameRecursive(child, name);
			if (result != null) return result;
		}
		return null;
	}

	private T? FindNodeOfTypeRecursive<T>(Node node) where T : Node
	{
		if (node is T t) return t;
		foreach (var child in node.GetChildren())
		{
			var result = FindNodeOfTypeRecursive<T>(child);
			if (result != null) return result;
		}
		return null;
	}

	private int? FindBoneIndexByPattern(List<string> names, string[] patterns)
	{
		for (int i = 0; i < names.Count; i++)
		{
			var nameLower = names[i].ToLower();
			foreach (var p in patterns)
			{
				if (nameLower.Contains(p.ToLower()))
				{
					GD.Print($"[Worker] Bone pattern matched: '{names[i]}' contains '{p}' -> index {i}");
					return i;
				}
			}
		}
		return null;
	}

	private int? FindBoneIndexByPosition(List<string> names, Skeleton3D skeleton, bool leftSide, string type)
	{
		// Heuristic: use bone rest pose position to determine left/right and leg segment
		int bestIdx = -1;
		float bestScore = float.MinValue;

		for (int i = 0; i < names.Count; i++)
		{
			var rest = skeleton.GetBoneRest(i);
			var pos = rest.Origin;
			bool isLeft = leftSide ? pos.X < -0.05f : pos.X > 0.05f;
			if (!isLeft) continue;

			float score = 0f;
			if (type == "thigh") score = pos.Y; // Higher Y = thigh/hip
			else if (type == "shin") score = -Mathf.Abs(pos.Y); // Near zero Y (mid leg)
			else if (type == "foot") score = -pos.Y; // Lower Y = foot

			if (score > bestScore)
			{
				bestScore = score;
				bestIdx = i;
			}
		}
		return bestIdx;
	}

	private MeshInstance3D? FindMeshInstanceRecursive(Node node)
	{
		if (node is MeshInstance3D mi && mi.Mesh != null)
		{
			GD.Print($"[Worker] FindMeshInstanceRecursive: FOUND MeshInstance3D '{node.Name}'");
			return mi;
		}
		foreach (var child in node.GetChildren())
		{
			var result = FindMeshInstanceRecursive(child);
			if (result != null) return result;
		}
		return null;
	}

	public override void _PhysicsProcess(double delta)
	{
		// Kick input handling
		if (Input.IsMouseButtonPressed(MouseButton.Left) && _kickCooldownTimer <= 0f && !_isKicking && !_isSitting && !_sitAnimating)
		{
			GD.Print("[Worker] LMB pressed - starting kick");
			StartKick();
		}

		if (_kickCooldownTimer > 0f)
			_kickCooldownTimer -= (float)delta;

		// Sit/stand toggle with C key
		if (Input.IsKeyPressed(Key.C) && !_sitInputHandled && !_isKicking)
		{
			_sitInputHandled = true;
			StartSit(!_isSitting);
		}
		if (!Input.IsKeyPressed(Key.C))
			_sitInputHandled = false;

		if (_isKicking)
		{
			_kickTimer -= (float)delta;
			if (_kickTimer <= 0f)
			{
				_isKicking = false;
				_kickCooldownTimer = KickCooldown;
				ResetKickBones();
			}
		}

		// Camera-relative ground directions.
		var camBasis = _camera != null ? _camera.GlobalTransform.Basis : GlobalTransform.Basis;
		var forward = -camBasis.Z;
		var right = camBasis.X;
		forward.Y = 0;
		right.Y = 0;
		forward = forward.Normalized();
		right = right.Normalized();

		var dir = Vector3.Zero;
		if (Input.IsPhysicalKeyPressed(Key.W)) dir += forward;
		if (Input.IsPhysicalKeyPressed(Key.S)) dir += -forward;
		if (Input.IsPhysicalKeyPressed(Key.A)) dir += -right;
		if (Input.IsPhysicalKeyPressed(Key.D)) dir += right;

		dir.Y = 0;
		if (! _isKicking && !_isSitting && dir != Vector3.Zero)
		{
			Velocity = dir.Normalized() * MoveSpeed;
			var cameraForward = -camBasis.Z;
			cameraForward.Y = 0;
			cameraForward = cameraForward.Normalized();
			var targetAngle = Mathf.Atan2(cameraForward.X, cameraForward.Z);
			Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, targetAngle, TurnSpeed * (float)delta), 0);
		}
		else
		{
			Velocity = Vector3.Zero;
		}

		MoveAndSlide();

		// Update limb collision shapes to follow animated bone poses each frame
		UpdateBoneCollisions((float)delta);

		// Kick bone animation and hit detection during active kick
		if (_isKicking)
		{
			UpdateKickBones((float)delta);
			float progress = _kickAnimTimer / KickDuration;
			if (progress >= 0.35f && progress <= 0.55f && !_kickHitRegistered)
			{
				PerformKickHit();
				_kickHitRegistered = true;
			}
			if (progress > 0.55f)
			{
				_kickHitRegistered = false;
			}
		}

		// Sit bone animation — moves bones and collision shapes to sitting/standing pose
		if (_sitAnimating)
		{
			UpdateSitBones((float)delta);
		}

		// Natural arm swing while walking — opposite arms, hanging down, swinging forward/back (orthogonal axis)
		// Hang-down applied to arm bones (origin at shoulder joint) so hands hang from shoulders, not body center
		if (_skeleton != null && Velocity != Vector3.Zero && !_isKicking && !_isSitting && !_sitAnimating)
		{
			_walkTimer += (float)delta;
			float swing = Mathf.Sin(_walkTimer * ArmSwingSpeed) * ArmSwingAngle;

			var rightHangDown = new Quaternion(ArmHangDownAxis, RightArmHangDownAngle);
			var leftHangDown = new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle);

			if (_rightArmIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightArmIdx, rightHangDown * new Quaternion(new Vector3(0, 1, 0), swing));
			if (_leftArmIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftArmIdx, leftHangDown * new Quaternion(new Vector3(0, 1, 0), swing));
		}
		else if (_skeleton != null && Velocity == Vector3.Zero && !_isKicking && !_isSitting && !_sitAnimating)
		{
			// Return arms to neutral hanging-down pose when standing still
			var rightHangDown = new Quaternion(ArmHangDownAxis, RightArmHangDownAngle);
			var leftHangDown = new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle);
			if (_rightArmIdx >= 0) _skeleton.SetBonePoseRotation(_rightArmIdx, rightHangDown);
			if (_leftArmIdx >= 0) _skeleton.SetBonePoseRotation(_leftArmIdx, leftHangDown);
			_walkTimer = 0f;
		}

		// Walking leg animation — alternating gait, one leg forward at a time, scaled by movement speed
		if (_skeleton != null && Velocity != Vector3.Zero && !_isKicking && !_isSitting && !_sitAnimating)
		{
			_walkTimer += (float)delta;

			// Determine movement direction relative to camera: forward/backward vs sideways
			Vector3 moveDir = Velocity.Normalized();
			float forwardDot = moveDir.Dot(forward);
			float rightDot = moveDir.Dot(right);

			if (Mathf.Abs(forwardDot) >= Mathf.Abs(rightDot))
			{
				// Forward/backward movement — swing legs around X axis (unchanged)
				float legPhase = Mathf.Sin(_walkTimer * WalkLegSpeed) * WalkLegAngle;

				// Left leg forward when sine positive, right leg forward when negative (alternating)
				if (_leftThighBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftThighBoneIdx, new Quaternion(ThighRotationAxis, legPhase));
				if (_leftShinBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftShinBoneIdx, new Quaternion(ShinRotationAxis, legPhase * 0.5f));
				if (_rightThighBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightThighBoneIdx, new Quaternion(ThighRotationAxis, -legPhase));
				if (_rightShinBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightShinBoneIdx, new Quaternion(ShinRotationAxis, -legPhase * 0.5f));
				if (_leftFootBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftFootBoneIdx, Quaternion.Identity);
				if (_rightFootBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightFootBoneIdx, Quaternion.Identity);
			}
			else
			{
				// Sideways movement (strafe) — whole leg rotates around Z axis
				// Left leg swings left (outward), right leg swings right (outward) — they diverge from center.
				// Abs() keeps angle always positive so legs only swing outward, never inward.
				float strafePhase = Mathf.Abs(Mathf.Sin(_walkTimer * WalkLegSpeed)) * StrafeLegAngle;

				// Flipped signs: mirrored skeleton bones need opposite sign to swing outward visually.
				// Left leg swings right visually on negative Z, so use positive Z to swing left.
				// Right leg swings left visually on positive Z, so use negative Z to swing right.
				if (_leftThighBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftThighBoneIdx, new Quaternion(new Vector3(0, 0, 1), strafePhase));
				if (_leftShinBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftShinBoneIdx, new Quaternion(new Vector3(0, 0, 1), strafePhase * 0.5f));
				if (_leftFootBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftFootBoneIdx, Quaternion.Identity);
				if (_rightThighBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightThighBoneIdx, new Quaternion(new Vector3(0, 0, 1), -strafePhase));
				if (_rightShinBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightShinBoneIdx, new Quaternion(new Vector3(0, 0, 1), -strafePhase * 0.5f));
				if (_rightFootBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightFootBoneIdx, Quaternion.Identity);
			}
		}
		else if (_skeleton != null && Velocity == Vector3.Zero && !_isKicking && !_isSitting && !_sitAnimating)
		{
			// Return legs to neutral hanging pose when standing still
			if (_leftThighBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftThighBoneIdx, Quaternion.Identity);
			if (_leftShinBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftShinBoneIdx, Quaternion.Identity);
			if (_leftFootBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftFootBoneIdx, Quaternion.Identity);
			if (_rightThighBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightThighBoneIdx, Quaternion.Identity);
			if (_rightShinBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightShinBoneIdx, Quaternion.Identity);
			if (_rightFootBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightFootBoneIdx, Quaternion.Identity);
			_walkTimer = 0f;
		}

		// Body lean forward/backward when walking — no side incline when strafing
		if (_armature != null && !_isSitting && !_sitAnimating)
		{
			float targetPitch = 0f;

			if (Velocity != Vector3.Zero)
			{
				Vector3 moveDir = Velocity.Normalized();
				float forwardDot = moveDir.Dot(forward);
				targetPitch = forwardDot * BodyLeanAmount; // forward = positive, backward = negative
			}

			float currentPitch = _armature.Rotation.X;
			float newPitch = Mathf.LerpAngle(currentPitch, targetPitch, BodyLeanSpeed * (float)delta);
			_armature.Rotation = new Vector3(newPitch, _armature.Rotation.Y, 0f);
		}

		// Check collisions after moving (squish only when not kicking)
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var collision = GetSlideCollision(i);
			if (collision != null)
			{
				var collider = collision.GetCollider();
				if (!_isKicking)
				{
					SquishVertices(collision.GetNormal());
				}

				if (collider is RigidBody3D rb)
				{
					var pushDir = -collision.GetNormal();
					pushDir.Y = 0;
					if (pushDir != Vector3.Zero)
					{
						pushDir = pushDir.Normalized();
						rb.ApplyCentralImpulse(pushDir * MoveSpeed * rb.Mass * 0.5f);
					}
				}
			}
		}

		// Recover squish over time (only when not kicking)
		if (!_isKicking && _vertexOffsets != null)
		{
			bool anyOffset = false;
			for (int i = 0; i < _vertexOffsets.Length; i++)
			{
				if (Mathf.Abs(_vertexOffsets[i]) > 0.001f)
				{
					_vertexOffsets[i] = Mathf.MoveToward(_vertexOffsets[i], 0f, SquishRecoverySpeed * (float)delta);
					anyOffset = true;
				}
			}
			if (anyOffset) ApplyVertexOffsets();
		}
	}

	private void StartKick()
	{
		_isKicking = true;
		_kickTimer = KickDuration;
		_kickAnimTimer = 0f;

		// Stop movement when kick starts
		Velocity = Vector3.Zero;

		// Reset legs to neutral pose before kick animation begins
		ResetKickBones();

		if (_vertexOffsets != null)
		{
			for (int i = 0; i < _vertexOffsets.Length; i++)
			{
				_vertexOffsets[i] = 0f;
			}
		}
		ApplyVertexOffsets();

		GD.Print("[Worker] Kick started!");
	}

	private void StartSit(bool sitDown)
	{
		_sitAnimDown = sitDown;
		_sitTimer = 0f;
		_sitAnimating = true;

		if (sitDown)
		{
			// Sitting down: not fully seated until animation completes
			_isSitting = false;
			// Reset all bones to neutral before sit-down animation begins
			ResetSitBones();
		}
		else
		{
			// Standing up: still seated until animation completes
			_isSitting = true;
			// Do NOT reset bones — start from current sit pose
		}

		// Stop movement when sit/stand starts
		Velocity = Vector3.Zero;

		GD.Print($"[Worker] Sit {(sitDown ? "down" : "up")} started!");
	}

	private void ResetSitBones()
	{
		if (_skeleton == null) return;
		if (_leftThighBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftThighBoneIdx, Quaternion.Identity);
		if (_leftShinBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftShinBoneIdx, Quaternion.Identity);
		if (_leftFootBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftFootBoneIdx, Quaternion.Identity);
		if (_rightThighBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightThighBoneIdx, Quaternion.Identity);
		if (_rightShinBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightShinBoneIdx, Quaternion.Identity);
		if (_rightFootBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightFootBoneIdx, Quaternion.Identity);
		if (_rightArmIdx >= 0) _skeleton.SetBonePoseRotation(_rightArmIdx, new Quaternion(ArmHangDownAxis, RightArmHangDownAngle));
		if (_leftArmIdx >= 0) _skeleton.SetBonePoseRotation(_leftArmIdx, new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle));
		if (_armature != null) _armature.Rotation = Vector3.Zero;
	}

	private void ResetKickBones()
	{
		if (_skeleton == null) return;
		if (_leftThighBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftThighBoneIdx, Quaternion.Identity);
		if (_leftShinBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftShinBoneIdx, Quaternion.Identity);
		if (_leftFootBoneIdx >= 0) _skeleton.SetBonePoseRotation(_leftFootBoneIdx, Quaternion.Identity);
		if (_rightThighBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightThighBoneIdx, Quaternion.Identity);
		if (_rightShinBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightShinBoneIdx, Quaternion.Identity);
		if (_rightFootBoneIdx >= 0) _skeleton.SetBonePoseRotation(_rightFootBoneIdx, Quaternion.Identity);
		if (_rightArmIdx >= 0) _skeleton.SetBonePoseRotation(_rightArmIdx, new Quaternion(ArmHangDownAxis, RightArmHangDownAngle));
		if (_leftArmIdx >= 0) _skeleton.SetBonePoseRotation(_leftArmIdx, new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle));
	}

	private void UpdateKickBones(float delta)
	{
		if (_skeleton == null || _leftThighBoneIdx < 0) return;

		_kickAnimTimer += delta;
		float progress = _kickAnimTimer / KickDuration;

		float thighAngle = 0f;
		float shinAngle = 0f;

		if (progress < 0.4f)
		{
			float t = progress / 0.4f;
			float ease = Mathf.Sin(t * Mathf.Pi * 0.5f);
			thighAngle = KickDirectionMultiplier * KickThighAngle * ease;
			shinAngle = KickDirectionMultiplier * KickShinAngle * ease;
		}
		else
		{
			float t = (progress - 0.4f) / 0.6f;
			float ease = Mathf.Cos(t * Mathf.Pi * 0.5f);
			thighAngle = KickDirectionMultiplier * KickThighAngle * ease;
			shinAngle = KickDirectionMultiplier * KickShinAngle * ease;
		}

		// Rotate thigh around configured axis (hip hinge)
		if (_leftThighBoneIdx >= 0)
			_skeleton.SetBonePoseRotation(_leftThighBoneIdx, new Quaternion(ThighRotationAxis, thighAngle));

		// Rotate shin around configured axis (knee hinge)
		if (_leftShinBoneIdx >= 0)
			_skeleton.SetBonePoseRotation(_leftShinBoneIdx, new Quaternion(ShinRotationAxis, shinAngle));

		if (_leftFootBoneIdx >= 0)
			_skeleton.SetBonePoseRotation(_leftFootBoneIdx, new Quaternion(ShinRotationAxis, shinAngle * 0.5f));
	}

	private void UpdateSitBones(float delta)
	{
		if (_skeleton == null) return;

		_sitTimer += delta;
		float progress = Mathf.Clamp(_sitTimer / SitDuration, 0f, 1f);

		// Ease in-out for natural sit/stand motion
		float ease = Mathf.Sin(progress * Mathf.Pi * 0.5f);

		if (_sitAnimDown)
		{
			// Sitting down: thighs forward, shins back, torso forward
			float thighAngle = SitThighAngle * ease;
			float shinAngle = SitShinAngle * ease;
			float torsoAngle = SitTorsoAngle * ease;

			if (_leftThighBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftThighBoneIdx, new Quaternion(new Vector3(1, 0, 0), thighAngle));
			if (_leftShinBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftShinBoneIdx, new Quaternion(new Vector3(1, 0, 0), shinAngle));
			if (_leftFootBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftFootBoneIdx, Quaternion.Identity);
			if (_rightThighBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightThighBoneIdx, new Quaternion(new Vector3(1, 0, 0), thighAngle));
			if (_rightShinBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightShinBoneIdx, new Quaternion(new Vector3(1, 0, 0), shinAngle));
			if (_rightFootBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightFootBoneIdx, Quaternion.Identity);

			// Lean torso forward
			if (_armature != null)
				_armature.Rotation = new Vector3(torsoAngle, _armature.Rotation.Y, _armature.Rotation.Z);

			// Arms hang down during sit
			if (_rightArmIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightArmIdx, new Quaternion(ArmHangDownAxis, RightArmHangDownAngle));
			if (_leftArmIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftArmIdx, new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle));
		}
		else
		{
			// Standing up: return all to neutral
			float thighAngle = SitThighAngle * (1f - ease);
			float shinAngle = SitShinAngle * (1f - ease);
			float torsoAngle = SitTorsoAngle * (1f - ease);

			if (_leftThighBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftThighBoneIdx, new Quaternion(new Vector3(1, 0, 0), thighAngle));
			if (_leftShinBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftShinBoneIdx, new Quaternion(new Vector3(1, 0, 0), shinAngle));
			if (_leftFootBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftFootBoneIdx, Quaternion.Identity);
			if (_rightThighBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightThighBoneIdx, new Quaternion(new Vector3(1, 0, 0), thighAngle));
			if (_rightShinBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightShinBoneIdx, new Quaternion(new Vector3(1, 0, 0), shinAngle));
			if (_rightFootBoneIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightFootBoneIdx, Quaternion.Identity);

			if (_armature != null)
				_armature.Rotation = new Vector3(torsoAngle, _armature.Rotation.Y, _armature.Rotation.Z);

			// Arms hang down during stand-up too
			if (_rightArmIdx >= 0)
				_skeleton.SetBonePoseRotation(_rightArmIdx, new Quaternion(ArmHangDownAxis, RightArmHangDownAngle));
			if (_leftArmIdx >= 0)
				_skeleton.SetBonePoseRotation(_leftArmIdx, new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle));
		}

		// When animation completes, finalize state
		if (progress >= 1f)
		{
			_isSitting = _sitAnimDown;
			_sitAnimating = false;
			if (_sitAnimDown)
			{
				// Stay in sitting pose
				if (_leftThighBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftThighBoneIdx, new Quaternion(new Vector3(1, 0, 0), SitThighAngle));
				if (_leftShinBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftShinBoneIdx, new Quaternion(new Vector3(1, 0, 0), SitShinAngle));
				if (_rightThighBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightThighBoneIdx, new Quaternion(new Vector3(1, 0, 0), SitThighAngle));
				if (_rightShinBoneIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightShinBoneIdx, new Quaternion(new Vector3(1, 0, 0), SitShinAngle));
				if (_armature != null)
					_armature.Rotation = new Vector3(SitTorsoAngle, _armature.Rotation.Y, _armature.Rotation.Z);
				if (_rightArmIdx >= 0)
					_skeleton.SetBonePoseRotation(_rightArmIdx, new Quaternion(ArmHangDownAxis, RightArmHangDownAngle));
				if (_leftArmIdx >= 0)
					_skeleton.SetBonePoseRotation(_leftArmIdx, new Quaternion(ArmHangDownAxis, LeftArmHangDownAngle));
			}
			else
			{
				// Return to standing neutral
				ResetSitBones();
			}
		}
	}

	private void SetupVertexBuffers()
	{
		if (_arrayMesh == null) return;
		var arrays = _arrayMesh.SurfaceGetArrays(0);
		var verts = arrays[(int)ArrayMesh.ArrayType.Vertex];

		GD.Print($"[Worker] SetupVertexBuffers: verts VariantType = {verts.VariantType}");

		if (verts.VariantType == Variant.Type.PackedVector3Array)
		{
			var packedArray = verts.AsVector3Array();
			_originalVerts = new Vector3[packedArray.Length];
			for (int i = 0; i < packedArray.Length; i++)
			{
				_originalVerts[i] = packedArray[i];
			}
			GD.Print($"[Worker] Got PackedVector3Array with {packedArray.Length} vertices");
		}
		else
		{
			GD.PrintErr($"[Worker] Unknown vertex array type: {verts.VariantType}");
		}

		if (_originalVerts != null && _originalVerts.Length > 0)
		{
			_currentVerts = new Vector3[_originalVerts.Length];
			_vertexOffsets = new float[_originalVerts.Length];
			GD.Print($"[Worker] SetupVertexBuffers: _originalVerts length = {_originalVerts.Length}");
		}
	}

	private void SquishVertices(Vector3 normal)
	{
		if (_arrayMesh == null || _originalVerts == null || _vertexOffsets == null || _mesh == null) return;

		var localNormal = (GlobalTransform.Basis.Inverse() * normal).Normalized();

		for (int i = 0; i < _originalVerts.Length; i++)
		{
			var vertNormal = _originalVerts[i].Normalized();
			float alignment = -localNormal.Dot(vertNormal);
			if (alignment > 0.2f)
			{
				_vertexOffsets[i] = -alignment * SquishAmount;
			}
		}
		ApplyVertexOffsets();
	}

	private void ApplyVertexOffsets()
	{
		if (_arrayMesh == null || _originalVerts == null || _vertexOffsets == null || _mesh == null) return;

		var deformed = new Vector3[_originalVerts.Length];
		for (int i = 0; i < _originalVerts.Length; i++)
		{
			var offsetDir = _originalVerts[i].Normalized();
			deformed[i] = _originalVerts[i] + offsetDir * _vertexOffsets[i];
		}

		var arrays = _arrayMesh.SurfaceGetArrays(0);
		var newArrays = new Godot.Collections.Array(arrays);
		newArrays[(int)ArrayMesh.ArrayType.Vertex] = deformed;
		var newMesh = new ArrayMesh();
		newMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, newArrays);
		for (int s = 1; s < _arrayMesh.GetSurfaceCount(); s++)
		{
			var sa = _arrayMesh.SurfaceGetArrays(s);
			newMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, sa);
		}
		_mesh.Mesh = newMesh;
		_arrayMesh = newMesh;
	}

	private void PerformKickHit()
	{
		var kickOrigin = GlobalPosition + Vector3.Up * 0.5f;
		var kickDirection = -GlobalTransform.Basis.Z;
		kickDirection.Y = 0;
		kickDirection = kickDirection.Normalized();

		var spaceState = GetWorld3D().DirectSpaceState;
		var query = PhysicsRayQueryParameters3D.Create(kickOrigin, kickOrigin + kickDirection * KickRange);
		query.CollisionMask = 3;
		query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

		var result = spaceState.IntersectRay(query);
		if (result.Count > 0)
		{
			var collider = result["collider"].AsGodotObject();
			var hitPosition = (Vector3)result["position"];

			GD.Print($"[Worker] Kick hit: {collider?.GetType().Name ?? "null"}");

			if (collider is RigidBody3D rb)
			{
				var impulse = kickDirection * KickForce * rb.Mass;
				impulse.Y = KickForce * 0.5f;
				rb.ApplyImpulse(impulse, hitPosition - rb.GlobalPosition);
			}
		}
	}
}