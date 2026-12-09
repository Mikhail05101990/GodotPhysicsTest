using System.Linq;
using Godot;

// Generates precise collision for mushroom using ConvexPolygonShape3D from mesh vertices.
// Falls back to primitive shapes (capsule + sphere) if generation fails.
public partial class MushroomCollision : RigidBody3D
{
	public override void _Ready()
	{
		var modelRoot = GetNode<Node3D>("Model");
		if (modelRoot == null)
		{
			GD.PrintErr("MushroomCollision: No Model child found");
			return;
		}

		var meshInstance = FindMeshInstance(modelRoot);
		if (meshInstance?.Mesh == null)
		{
			GD.PrintErr("MushroomCollision: No mesh found in Model instanced scene");
			return;
		}

		CreateCollisionShape(meshInstance);
	}

	private MeshInstance3D FindMeshInstance(Node node)
	{
		if (node is MeshInstance3D mi && mi.Mesh != null)
			return mi;
		
		foreach (var child in node.GetChildren())
		{
			var result = FindMeshInstance(child);
			if (result != null)
				return result;
		}
		return null;
	}

	private void CreateCollisionShape(MeshInstance3D meshInstance)
	{
		var mesh = meshInstance.Mesh;
		if (mesh == null) return;

		// Get mesh AABB in local space
		var aabb = mesh.GetAabb();
		
		// Calculate mesh bottom relative to RigidBody3D
		float meshBottomLocal = meshInstance.Position.Y + aabb.Position.Y;
		
		// Move RigidBody3D so mesh bottom sits at world y=0
		var globalPos = GlobalPosition;
		globalPos.Y = -meshBottomLocal;
		GlobalPosition = globalPos;
		
		GD.Print($"MushroomCollision: mesh AABB={aabb}, meshBottomLocal={meshBottomLocal}, GlobalPosition.Y={GlobalPosition.Y}");

		// Try Option 1: ConvexPolygonShape3D from mesh vertices
		if (TryCreateConvexCollision(meshInstance, aabb))
			return;

		// Option 2: Primitive shapes (capsule stem + sphere cap) - very robust
		CreatePrimitiveCollision(meshInstance, aabb);
	}

	private bool TryCreateConvexCollision(MeshInstance3D meshInstance, Aabb aabb)
	{
		try
		{
			var points = new Godot.Collections.Array<Vector3>();
			
			for (int i = 0; i < meshInstance.Mesh.GetSurfaceCount(); i++)
			{
				var arrays = meshInstance.Mesh.SurfaceGetArrays(i);
				if (arrays.Count > 0)
				{
					var vertexArray = arrays[0];
					if (vertexArray.VariantType == Variant.Type.Array)
					{
						var arr = vertexArray.AsGodotArray();
						foreach (Variant v in arr)
						{
							if (v.VariantType == Variant.Type.Vector3)
							{
								points.Add(v.AsVector3());
							}
						}
					}
				}
			}
			
			if (points.Count < 4)
			{
				GD.Print("MushroomCollision: Not enough points for convex hull");
				return false;
			}

			// Use Godot 4.3+ static method if available, otherwise manual
			var convex = new ConvexPolygonShape3D();
			convex.Points = points.ToArray();
			
			var colShape = new CollisionShape3D();
			colShape.Shape = convex;
			colShape.Name = "ConvexCollision";
			AddChild(colShape);
			colShape.Owner = this;
			colShape.Position = meshInstance.Position;
			
			GD.Print($"MushroomCollision: Created convex collision with {points.Count} points");
			return true;
		}
		catch (System.Exception e)
		{
			GD.PrintErr($"MushroomCollision: Convex generation failed: {e.Message}");
			return false;
		}
	}

	private void CreatePrimitiveCollision(MeshInstance3D meshInstance, Aabb aabb)
	{
		// Mushroom ≈ capsule stem + sphere cap
		// AABB gives us: height = aabb.Size.Y, width = aabb.Size.X, depth = aabb.Size.Z
		
		float height = aabb.Size.Y;
		float radius = Mathf.Max(aabb.Size.X, aabb.Size.Z) * 0.5f;
		
		// Stem: capsule covering lower ~60% of height
		float stemHeight = height * 0.6f;
		float stemRadius = radius * 0.4f;
		
		// Cap: sphere at top ~40% of height
		float capRadius = radius * 1.1f;
		
		// Stem capsule (vertical)
		var stemCapsule = new CapsuleShape3D();
		stemCapsule.Radius = stemRadius;
		stemCapsule.Height = stemHeight - 2.0f * stemRadius;
		if (stemCapsule.Height < 0.1f) stemCapsule.Height = 0.1f;
		
		var stemCol = new CollisionShape3D();
		stemCol.Shape = stemCapsule;
		stemCol.Name = "StemCollision";
		AddChild(stemCol);
		stemCol.Owner = this;
		// Position at stem center (lower portion)
		stemCol.Position = meshInstance.Position + new Vector3(aabb.Position.X + aabb.Size.X * 0.5f, 
			aabb.Position.Y + stemHeight * 0.5f, aabb.Position.Z + aabb.Size.Z * 0.5f);
		
		// Cap sphere
		var capSphere = new SphereShape3D();
		capSphere.Radius = capRadius;
		
		var capCol = new CollisionShape3D();
		capCol.Shape = capSphere;
		capCol.Name = "CapCollision";
		AddChild(capCol);
		capCol.Owner = this;
		// Position at cap center (upper portion)
		float capCenterY = aabb.Position.Y + height - capRadius;
		capCol.Position = meshInstance.Position + new Vector3(aabb.Position.X + aabb.Size.X * 0.5f,
			capCenterY, aabb.Position.Z + aabb.Size.Z * 0.5f);
		
		GD.Print($"MushroomCollision: Created primitive collision - stem capsule(r={stemRadius}, h={stemCapsule.Height}) + cap sphere(r={capRadius})");
	}
}