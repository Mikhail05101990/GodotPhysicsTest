using Godot;

// Follows the worker at a fixed offset, and rotates that offset around the worker
// on mouse move. The camera always looks at the worker.
public partial class CameraFollow : Camera3D
{
	// Base offset from the worker (before rotation), in world space.
	[Export] public Vector3 Offset { get; set; } = new Vector3(0f, 3f, 6f);

	// Mouse look sensitivity (radians per pixel).
	[Export] public float MouseSensitivity { get; set; } = 0.003f;

	private Node3D? _target;
	private float _yaw;
	private float _pitch;

	public override void _Ready()
	{
		// Resolve the worker from the scene tree (the node named "Worker").
		_target = GetTree().Root.FindChild("Worker", true, false) as Node3D;

		// Capture initial yaw/pitch from the camera's existing transform so
		// there's no jump on the first frame.
		_yaw = Rotation.Y;
		_pitch = Rotation.X;

		Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	public override void _Input(InputEvent @event)
	{
		if (@event is InputEventMouseMotion mouseMotion)
		{
			// Only rotate once the mouse is captured.
			if (Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				_yaw -= mouseMotion.Relative.X * MouseSensitivity;
				// Inverted Y: mouse up → pitch up (camera looks up, away from ground).
				_pitch += mouseMotion.Relative.Y * MouseSensitivity;
				// Clamp so the camera never flips over the top (gimbal lock).
				// Range: looking slightly up (-0.5) to nearly straight down (1.3).
				_pitch = Mathf.Clamp(_pitch, -0.5f, 1.3f);
			}
		}
		else if (@event is InputEventKey key && key.Pressed && key.Keycode == Key.Escape)
		{
			GetTree().Quit();
		}
	}

	public override void _Process(double delta)
	{
		if (_target == null)
			return;

		// Rotate the base offset around the worker by yaw (around Y) and pitch.
		var basis = Basis.FromEuler(new Vector3(_pitch, _yaw, 0f));
		var rotatedOffset = basis * Offset;

		GlobalPosition = _target.GlobalPosition + rotatedOffset;
		LookAt(_target.GlobalPosition, Vector3.Up);
	}
}