using Godot;

// Aligns the RigidBody3D so its visual mesh bottom sits exactly on y=0 (ground).
// Keeps visual mesh and collision shapes at local origin, moves the RigidBody3D itself.
// Also resizes collision shapes to match the visual mesh AABB.
public partial class RigidBodyMeshAligner : RigidBody3D
{
	public override void _Ready()
	{
		// Find all MeshInstance3D children (including nested).
		var meshes = new Godot.Collections.Array<MeshInstance3D>();
		FindMeshes(this, meshes);

		// Find all CollisionShape3D children (direct children of RigidBody3D only, not nested under meshes).
		var collisions = new Godot.Collections.Array<CollisionShape3D>();
		foreach (var child in GetChildren())
		{
			if (child is CollisionShape3D cs)
			{
				collisions.Add(cs);
			}
		}

		// Calculate the mesh's bottom in local space (relative to RigidBody3D).
		// Also capture the mesh AABB for collision fitting.
		float meshBottomLocal = 0f;
		Aabb meshAabb = new Aabb();
		bool hasMesh = false;

		foreach (var mesh in meshes)
		{
			if (mesh.Mesh != null)
			{
				var aabb = mesh.Mesh.GetAabb();
				// Mesh bottom in mesh local space is aabb.Position.Y
				// Mesh position relative to RigidBody3D is mesh.Position
				meshBottomLocal = mesh.Position.Y + aabb.Position.Y;
				meshAabb = aabb;
				hasMesh = true;
				break; // Use first mesh
			}
		}

		if (!hasMesh) return;

		// Move RigidBody3D so mesh bottom sits at world y=0.
		// Current world position of mesh bottom = GlobalPosition.Y + meshBottomLocal
		// We want it to be 0, so GlobalPosition.Y = -meshBottomLocal
		var globalPos = GlobalPosition;
		globalPos.Y = -meshBottomLocal;
		GlobalPosition = globalPos;

		// Ensure visual mesh and collision shapes stay at local origin (0,0,0).
		// Skip if mesh has a ConvexPolygonShape3D collision child (imported collision).
		foreach (var mesh in meshes)
		{
			if (!HasConvexCollisionChild(mesh))
			{
				mesh.Position = Vector3.Zero;
			}
		}

		// Resize collision shapes (direct children only) to match mesh AABB.
		foreach (var col in collisions)
		{
			col.Position = Vector3.Zero;
			FitCollisionShape(col, meshAabb);
		}
	}

	private void FitCollisionShape(CollisionShape3D col, Aabb targetAabb)
	{
		if (col.Shape == null) return;

		var center = targetAabb.Position + targetAabb.Size * 0.5f;
		var size = targetAabb.Size;

		if (col.Shape is BoxShape3D box)
		{
			box.Size = size;
			col.Position = center;
		}
		else if (col.Shape is CapsuleShape3D capsule)
		{
			// Fit capsule: height = mesh height - 2*radius, radius = max(width, depth)/2
			float radius = Mathf.Max(size.X, size.Z) * 0.5f;
			radius = Mathf.Clamp(radius, 0.1f, 1.0f);
			float cylinderHeight = Mathf.Max(size.Y - 2.0f * radius, 0.1f);
			capsule.Radius = radius;
			capsule.Height = cylinderHeight;
			col.Position = new Vector3(center.X, size.Y * 0.5f, center.Z);
		}
		else if (col.Shape is SphereShape3D sphere)
		{
			// Fit sphere to encompass the AABB
			float radius = Mathf.Max(size.X, Mathf.Max(size.Y, size.Z)) * 0.5f;
			sphere.Radius = radius;
			col.Position = center;
		}
	}

	private void FindMeshes(Node node, Godot.Collections.Array<MeshInstance3D> meshes)
	{
		if (node is MeshInstance3D mi)
		{
			meshes.Add(mi);
		}
		foreach (var child in node.GetChildren())
		{
			FindMeshes(child, meshes);
		}
	}

	private bool HasConvexCollisionChild(Node node)
	{
		if (node is CollisionShape3D cs && cs.Shape is ConvexPolygonShape3D)
		{
			return true;
		}
		foreach (var child in node.GetChildren())
		{
			if (HasConvexCollisionChild(child))
			{
				return true;
			}
		}
		return false;
	}
}