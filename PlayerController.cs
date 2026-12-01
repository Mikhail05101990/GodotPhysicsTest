using Godot;

// Moves the cube with W/A/S/D, relative to where the camera is looking.
// Before moving, it checks the destination for obstacles (e.g. the mushroom)
// and blocks/slides instead of passing through. The cube stays a plain Node3D.
public partial class PlayerController : Node3D
{
	[Export] public float MoveSpeed { get; set; } = 5.0f;

	// Collision probe reused every frame (allocated once to avoid leaks).
	private readonly BoxShape3D _probe = new() { Size = new Vector3(0.8f, 0.8f, 0.8f) };
	private readonly PhysicsShapeQueryParameters3D _query = new();
	private Camera3D? _camera;

	public override void _Ready()
	{
		_camera = GetTree().Root.FindChild("Camera3D", true, false) as Camera3D;
		_query.Shape = _probe;
		_query.CollideWithBodies = true;
	}

	private Camera3D? _camera;

	public override void _Ready()
	{
		_camera = GetTree().Root.FindChild("Camera3D", true, false) as Camera3D;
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

	// Returns true if the probe box at 'pos' would overlap any obstacle.
	private bool Blocked(Vector3 pos)
	{
		_query.Transform = new Transform3D(Basis.Identity, pos);
		return GetWorld3D().DirectSpaceState.IntersectShape(_query, 1).Count > 0;
	}

	public override void _ExitTree()
	{
		// Release the query/shape we created so nothing leaks at exit.
		_query.Dispose();
		_probe.Dispose();
	}
}