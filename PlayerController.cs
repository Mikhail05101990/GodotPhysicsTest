using Godot;

// Moves the cube with the W, A, S, D keys only.
public partial class PlayerController : Node3D
{
	[Export] public float MoveSpeed { get; set; } = 5.0f;

	public override void _Process(double delta)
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

		if (dir != Vector3.Zero)
		{
			// Keep movement horizontal.
			dir.Y = 0;
			GlobalPosition += dir.Normalized() * MoveSpeed * (float)delta;
		}
	}
}