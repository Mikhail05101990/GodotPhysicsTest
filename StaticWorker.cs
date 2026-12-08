using Godot;

// Static human worker unit using imported male_base.glb model.
// StaticBody3D - fixed in place, won't fall or move.
public partial class StaticWorker : StaticBody3D
{
	public override void _Ready()
	{
		// Load the male_base.glb model.
		var scene = GD.Load<PackedScene>("res://male_base.glb");
		if (scene != null)
		{
			var inst = scene.Instantiate<Node3D>();
			AddChild(inst);
			// Center the model at origin and scale if needed.
			inst.Position = new Vector3(0, 0, 0);
			// If the model is not 1.8m tall, adjust scale here.
			// inst.Scale = new Vector3(1f, 1f, 1f);
		}

		// Collision capsule for human proportions.
		var collision = new CollisionShape3D
		{
			Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.0f },
			Position = new Vector3(0, 0.9f, 0)
		};
		AddChild(collision);
	}
}