using Godot;

// Automatically positions a MeshInstance3D so its bottom sits exactly on y=0 (ground).
// Attach to a MeshInstance3D node.
public partial class MeshGroundAligner : MeshInstance3D
{
	public override void _Ready()
	{
		if (Mesh == null) return;

		// Get the mesh's AABB in local space.
		var aabb = Mesh.GetAabb();
		// aabb.Position is the minimum corner, aabb.Size is the extents.
		// The bottom of the mesh is at aabb.Position.Y.
		// To make bottom sit at y=0, we need to offset by -aabb.Position.Y.
		float bottomOffset = -aabb.Position.Y;

		Position = new Vector3(Position.X, bottomOffset, Position.Z);
	}
}