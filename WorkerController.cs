using Godot;

// Player controller for the human worker (CharacterBody3D).
// Moves with WASD relative to camera, has capsule collision, squishy deformation on contact.
public partial class WorkerController : CharacterBody3D
{
	[Export] public float MoveSpeed { get; set; } = 5.0f;
	[Export] public float TurnSpeed { get; set; } = 5.0f;
	[Export] public float SquishAmount { get; set; } = 0.3f;
	[Export] public float SquishRecoverySpeed { get; set; } = 8.0f;

	private Camera3D? _camera;
	private MeshInstance3D? _mesh;
	private ArrayMesh? _arrayMesh;
	private Vector3[]? _originalVerts;
	private Vector3[]? _currentVerts;
	private float[]? _vertexOffsets;

	public override void _Ready()
	{
		_camera = GetTree().Root.FindChild("Camera3D", true, false) as Camera3D;

		// Collision layers: layer 3 for worker-cube interaction
		CollisionLayer = 3;
		CollisionMask = 3;

		// Load and instantiate the male_base.glb model.
		var scene = GD.Load<PackedScene>("res://male_base.glb");
		if (scene != null)
		{
			var inst = scene.Instantiate<Node3D>();
			AddChild(inst);
			inst.Position = new Vector3(0, 0, 0);

			// Find the mesh in the instantiated scene.
			foreach (var child in inst.GetChildren())
			{
				if (child is MeshInstance3D mi && mi.Mesh != null)
				{
					_mesh = mi;
					break;
				}
			}
			// Also check if the root is a MeshInstance3D
			if (_mesh == null && inst is MeshInstance3D miRoot && miRoot.Mesh != null)
			{
				_mesh = miRoot;
			}
		}

		if (_mesh != null && _mesh.Mesh is ArrayMesh am)
		{
			_arrayMesh = am;
			SetupVertexBuffers();
		}

		// Align visual mesh so its bottom sits exactly on y=0 (ground).
		// Also create collision capsule that fits the mesh.
		Vector3 meshSize = new Vector3(1, 1.8f, 1); // fallback
		if (_mesh != null && _mesh.Mesh != null)
		{
			var aabb = _mesh.Mesh.GetAabb();
			meshSize = aabb.Size;
			float bottomOffset = -aabb.Position.Y;
			_mesh.Position = new Vector3(_mesh.Position.X, bottomOffset, _mesh.Position.Z);
		}

		// Collision capsule fitted to mesh: height = mesh height, radius = max(width, depth)/2
		// Capsule total height = cylinder height + 2*radius (hemispheres)
		// We want total height = meshSize.Y, so cylinder height = meshSize.Y - 2*radius
		float radius = Mathf.Max(meshSize.X, meshSize.Z) * 0.5f;
		radius = Mathf.Clamp(radius, 0.25f, 0.5f); // reasonable bounds
		float cylinderHeight = Mathf.Max(meshSize.Y - 2.0f * radius, 0.1f);
		float capsuleCenterY = meshSize.Y * 0.5f; // center of capsule at mesh center

		var collision = new CollisionShape3D
		{
			Shape = new CapsuleShape3D { Radius = radius, Height = cylinderHeight },
			Position = new Vector3(0, capsuleCenterY, 0)
		};
		AddChild(collision);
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
		{
			Velocity = dir.Normalized() * MoveSpeed;
			var targetAngle = Mathf.Atan2(dir.X, dir.Z);
			Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, targetAngle, TurnSpeed * (float)delta), 0);
		}
		else
		{
			Velocity = Vector3.Zero;
		}

		MoveAndSlide();

		// Check collisions after moving.
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			var collision = GetSlideCollision(i);
			if (collision != null)
			{
				SquishVertices(collision.GetNormal());

				// Push RigidBody3D objects we collide with.
				var collider = collision.GetCollider();
				if (collider is RigidBody3D rb)
				{
					var pushDir = -collision.GetNormal();
					pushDir.Y = 0; // Keep push horizontal
					if (pushDir != Vector3.Zero)
					{
						pushDir = pushDir.Normalized();
						rb.ApplyCentralImpulse(pushDir * MoveSpeed * rb.Mass * 0.5f);
					}
				}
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

	private void SetupVertexBuffers()
	{
		if (_arrayMesh == null) return;
		var arrays = _arrayMesh.SurfaceGetArrays(0);
		var verts = arrays[(int)ArrayMesh.ArrayType.Vertex];
		if (verts.Obj != null)
		{
			_originalVerts = (Vector3[])verts;
			_currentVerts = new Vector3[_originalVerts.Length];
			_vertexOffsets = new float[_originalVerts.Length];
		}
	}
}