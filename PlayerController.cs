using Godot;
using System.Collections.Generic;

// Moves the cube with W/A/S/D, relative to where the camera is looking.
// Collision is derived from the REAL geometry so contact matches the visible
// models (no gap, no visible intersection):
//   - The cube's probe box is built from its actual mesh bounds.
//   - The mushroom gets an exact trimesh collider generated from its mesh.
public partial class PlayerController : Node3D
{
	[Export] public float MoveSpeed { get; set; } = 5.0f;

	// Reused query + probe (allocated once, disposed on exit).
	private readonly PhysicsShapeQueryParameters3D _query = new();
	private BoxShape3D? _probe;
	private Vector3 _probeCenter;          // cube AABB center in cube-local space
	private readonly List<GodotObject> _owned = new(); // shapes/bodies we created

	private Camera3D? _camera;

	public override void _Ready()
	{
		_camera = GetTree().Root.FindChild("Camera3D", true, false) as Camera3D;

		// Build the probe from the cube model's real mesh bounds (local space).
		var aabb = ComputeLocalAabb(this);
		_probe = new BoxShape3D { Size = aabb.Size };
		_probeCenter = aabb.GetCenter();
		_owned.Add(_probe);

		_query.Shape = _probe;
		_query.CollideWithBodies = true;

		// Give the mushroom an exact trimesh collider from its mesh.
		var mushroom = GetTree().Root.FindChild("Mushroom", true, false) as Node3D;
		if (mushroom != null)
			BuildTrimeshBody(mushroom);
	}

	public override void _PhysicsProcess(double delta)
	{
		// Camera-relative ground directions (ignore pitch so W stays horizontal).
		var camBasis = _camera != null ? _camera.GlobalTransform.Basis : GlobalTransform.Basis;
		var forward = -camBasis.Z;
		var right = camBasis.X;
		forward.Y = 0;
		right.Y = 0;
		forward = forward.Normalized();
		right = right.Normalized();

		var dir = Vector3.Zero;
		if (Input.IsPhysicalKeyPressed(Key.W))
			dir += forward;
		if (Input.IsPhysicalKeyPressed(Key.S))
			dir += -forward;
		if (Input.IsPhysicalKeyPressed(Key.A))
			dir += -right;
		if (Input.IsPhysicalKeyPressed(Key.D))
			dir += right;

		if (dir == Vector3.Zero)
			return;

		var motion = dir.Normalized() * MoveSpeed * (float)delta;

		// Try full move; if blocked, try each axis separately so we slide along walls.
		if (!Blocked(GlobalPosition + motion))
		{
			GlobalPosition += motion;
		}
		else
		{
			var step = new Vector3(motion.X, 0, 0);
			if (step != Vector3.Zero && !Blocked(GlobalPosition + step))
				GlobalPosition += step;

			step = new Vector3(0, 0, motion.Z);
			if (step != Vector3.Zero && !Blocked(GlobalPosition + step))
				GlobalPosition += step;
		}
	}

	// True if the cube probe at 'pos' would overlap the mushroom.
	private bool Blocked(Vector3 pos)
	{
		// The cube never rotates, so the local AABB center maps straight to world.
		_query.Transform = new Transform3D(Basis.Identity, pos + _probeCenter);
		return GetWorld3D().DirectSpaceState.IntersectShape(_query, 1).Count > 0;
	}

	// Union of all descendant mesh AABBs, expressed in 'root' local space.
	private static Aabb ComputeLocalAabb(Node3D root)
	{
		var result = new Aabb();
		bool first = true;
		foreach (var mi in CollectMeshes(root))
		{
			if (mi.Mesh == null)
				continue;
			// Transform the mesh AABB into root-local space.
			var rel = root.GlobalTransform.AffineInverse() * mi.GlobalTransform;
			var box = rel * mi.GetAabb();
			if (first) { result = box; first = false; }
			else result = result.Merge(box);
		}
		return result;
	}

	// Adds a StaticBody3D with a trimesh shape per mesh under 'node'.
	private void BuildTrimeshBody(Node3D node)
	{
		var body = new StaticBody3D();
		node.AddChild(body);
		_owned.Add(body);

		var inv = node.GlobalTransform.AffineInverse();
		foreach (var mi in CollectMeshes(node))
		{
			if (mi.Mesh == null)
				continue;
			var shape = mi.Mesh.CreateTrimeshShape();
			if (shape == null)
				continue;
			_owned.Add(shape);

			var cs = new CollisionShape3D { Shape = shape };
			cs.Transform = inv * mi.GlobalTransform; // relative to the body
			body.AddChild(cs);
		}
	}

	private static IEnumerable<MeshInstance3D> CollectMeshes(Node node)
	{
		if (node is MeshInstance3D mi)
			yield return mi;
		foreach (var child in node.GetChildren())
			foreach (var m in CollectMeshes(child))
				yield return m;
	}

	public override void _ExitTree()
	{
		foreach (var o in _owned)
			o.Dispose();
		_owned.Clear();
	}
}