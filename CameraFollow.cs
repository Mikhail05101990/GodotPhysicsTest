using Godot;

// Follows the cube with a fixed offset. No rotation or zoom — the camera keeps
// a constant position relative to the cube and always looks at it.
public partial class CameraFollow : Camera3D
{
	// Fixed offset from the cube, in world space.
	[Export] public Vector3 Offset { get; set; } = new Vector3(0f, 3f, 6f);

	private Node3D? _target;

	public override void _Ready()
	{
		// Resolve the cube from the scene tree (the node named "Cube").
		_target = GetTree().Root.FindChild("Cube", true, false) as Node3D;
	}

	public override void _Process(double delta)
	{
		if (_target == null)
			return;

		// Keep a constant offset from the cube and always look at it.
		GlobalPosition = _target.GlobalPosition + Offset;
		LookAt(_target.GlobalPosition, Vector3.Up);
	}
}