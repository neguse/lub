using Lub;

// What the owner of the machine sets, in a window that F2 opens.
class Settings
{
    public bool Open = false;
    // The pull of the coil (N) while the claws close and go up, and on the way home.
    // Less than the prize needs, and its weight opens the claws.
    public float GrabForce = 40;
    public float HoldForce = 40;
    // Shows the parts inside of the head, and where the claws touch something.
    public bool Inspect = false;

    public void Draw()
    {
        if (!Open) return;
        Ui.SetNextWindow(20, 65, 260, 155);
        if (Ui.BeginWindow("Machine settings [F2]"))
        {
            GrabForce = Ui.SliderFloat("grab (N)", GrabForce, 0, 80);
            HoldForce = Ui.SliderFloat("hold (N)", HoldForce, 0, 80);
            Inspect = Ui.Checkbox("inspect mechanism", Inspect);
            if (Inspect) Ui.Text("orange: guides / contacts");
        }
        Ui.EndWindow();
    }
}
