using Godot;

// Moves the cube with W/A/S/D. Before moving, it checks the destination for
// obstacles (e.g. the mushroom) and blocks/slides instead of passing through.
// The cube stays a plain Node3D so it renders exactly as before.
public partial class PlayerController : Node3D
{
	[Export] public float MoveSpeed { get; set; } = 5.0f;

	// Collision box used to test the destination (roughly the cube's size).
	private readonly BoxShape3D _probe = new() { Size = new Vector3(0.8f, 0.8f, 0.8f) };

	public override void _PhysicsProcess(double delta)
	{
		var dir = Vector3.Zero;
		if (Input.IsPhysicalKeyPressed(Key.W))
			dir += Vector3.Forward;
		if (Input.IsPhysicalKeyPressed(Key.S))
			dir += Vector3.Back;
		if (Input.IsPhysicalKeyPressed(Key.A))
			dir += Vector3.Left;
		if (Input.IsPhysicalKeyPressed(Key.D))
			dir += Vector3.Right;

		dir.Y = 0;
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

	// Returns true if a box at 'pos' would overlap any obstacle.
	private bool Blocked(Vector3 pos)
	{
		var space = GetWorld3D().DirectSpaceState;
		var query = new PhysicsShapeQueryParameters3D
		{
			Shape = _probe,
			Transform = new Transform3D(Basis.Identity, pos),
			CollideWithBodies = true,
		};
		return space.IntersectShape(query, 1).Count > 0;
	}
}