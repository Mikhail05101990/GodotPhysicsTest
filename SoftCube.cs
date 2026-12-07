using Godot;
using System.Collections.Generic;

// A cube (CharacterBody3D) moved with WASD relative to the camera.
// When it contacts the mushroom, its mesh vertices deform ("squish")
// along the collision normal, giving a soft-body visual effect.
public partial class SoftCube : CharacterBody3D
{
	[Export] public float MoveSpeed { get; set; } = 5.0f;
	[Export] public float SquishAmount { get; set; } = 0.3f;    // how far vertices push in
	[Export] public float SquishRecoverySpeed { get; set; } = 8.0f; // how fast it bounces back

	private Camera3D? _camera;
	private MeshInstance3D? _mesh;
	private ArrayMesh? _arrayMesh;
	private Vector3[] _originalVerts;
	private Vector3[] _currentVerts;
	private float[] _vertexOffsets; // per-vertex squish along collision normal
	private Vector3 _lastCollisionNormal = Vector3.Zero;

	public override void _Ready()
	{
		_camera = GetTree().Root.FindChild("Camera3D", true, false) as Camera3D;

		// Find the mesh child.
		foreach (var child in GetChildren())
		{
			if (child is MeshInstance3D mi && mi.Mesh != null)
			{
				_mesh = mi;
				break;
			}
		}
		if (_mesh == null)
		{
			// Load from glb if not in scene.
			var scene = GD.Load<PackedScene>("res://cube.glb");
			var inst = scene.Instantiate();
			foreach (var mi in FindMeshes(inst))
			{
				_mesh = new MeshInstance3D { Mesh = mi.Mesh };
				AddChild(_mesh);
				break;
			}
			inst.Free();
		}

		// Convert to ArrayMesh so we can modify vertices at runtime.
		if (_mesh != null && _mesh.Mesh is ArrayMesh am)
		{
			_arrayMesh = am;
			SetupVertexBuffers();
		}

		// Give the mushroom an exact trimesh collider to deform against.
		var mushroom = GetTree().Root.FindChild("Mushroom", true, false) as Node3D;
		if (mushroom != null)
			BuildTrimeshBody(mushroom);
	}

	public override void _PhysicsProcess(double delta)
	{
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
		if (dir != Vector3.Zero)
			Velocity = dir.Normalized() * MoveSpeed;
		else
			Velocity = Vector3.Zero;

		MoveAndSlide();

		// Check slide collisions for squish.
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var collision = GetSlideCollision(i);
			var collider = collision.GetCollider();
			if (collider is StaticBody3D sb && sb.CollisionLayer == 1)
			{
				_lastCollisionNormal = collision.GetNormal();
				SquishVertices(_lastCollisionNormal);
			}
		}

		// Recover squish over time.
		if (_vertexOffsets != null)
		{
			for (int i = 0; i < _vertexOffsets.Length; i++)
			{
				if (Mathf.Abs(_vertexOffsets[i]) > 0.001f)
				{
					_vertexOffsets[i] = Mathf.MoveToward(_vertexOffsets[i], 0f, SquishRecoverySpeed * (float)delta);
				}
			}
			ApplyVertexOffsets();
		}
	}

	private void SquishVertices(Vector3 normal)
	{
		if (_arrayMesh == null || _originalVerts == null) return;

		// Transform normal to mesh local space.
		var localNormal = (GlobalTransform.Basis.Inverse() * normal).Normalized();

		// Push vertices that face the collision inward.
		for (int i = 0; i < _originalVerts.Length; i++)
		{
			var vertNormal = _originalVerts[i].Normalized();
			// Vertex faces the impact if its normal aligns with -impactNormal.
			float alignment = -localNormal.Dot(vertNormal);
			if (alignment > 0.2f) // only front-facing vertices
			{
				_vertexOffsets[i] = -alignment * SquishAmount;
			}
		}
		ApplyVertexOffsets();
	}

	private void ApplyVertexOffsets()
	{
		if (_arrayMesh == null || _originalVerts == null || _vertexOffsets == null) return;

		// Build deformed vertex array.
		var deformed = new Vector3[_originalVerts.Length];
		for (int i = 0; i < _originalVerts.Length; i++)
		{
			var offsetDir = _originalVerts[i].Normalized();
			deformed[i] = _originalVerts[i] + offsetDir * _vertexOffsets[i];
		}

		// Update the mesh surface by creating a new ArrayMesh.
		var arrays = _arrayMesh.SurfaceGetArrays(0);
		arrays[(int)ArrayMesh.ArrayType.Vertex] = deformed;
		var newMesh = new ArrayMesh();
		newMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		// Copy over other surfaces if any.
		for (int s = 1; s < _arrayMesh.GetSurfaceCount(); s++)
		{
			var sa = _arrayMesh.SurfaceGetArrays(s);
			newMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, sa);
		}
		_mesh.Mesh = newMesh;
		_arrayMesh = newMesh;
	}

	private void SetupVertexBuffers()
	{
		var arrays = _arrayMesh.SurfaceGetArrays(0);
		_originalVerts = (Vector3[])arrays[(int)ArrayMesh.ArrayType.Vertex];
		_currentVerts = new Vector3[_originalVerts.Length];
		_vertexOffsets = new float[_originalVerts.Length];
	}

	private void BuildTrimeshBody(Node3D node)
	{
		var body = new StaticBody3D();
		body.CollisionLayer = 1;
		node.AddChild(body);

		var inv = node.GlobalTransform.AffineInverse();
		foreach (var mi in FindMeshes(node))
		{
			if (mi.Mesh == null) continue;
			var shape = mi.Mesh.CreateTrimeshShape();
			if (shape == null) continue;
			var cs = new CollisionShape3D { Shape = shape };
			cs.Transform = inv * mi.GlobalTransform;
			body.AddChild(cs);
		}
	}

	private static System.Collections.Generic.IEnumerable<MeshInstance3D> FindMeshes(Node node)
	{
		if (node is MeshInstance3D mi)
			yield return mi;
		foreach (var child in node.GetChildren())
			foreach (var m in FindMeshes(child))
				yield return m;
	}
}