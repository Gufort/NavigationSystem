namespace Navigation
{
    public class Sensor
    {
        public float angle, distance;

        public Sensor(float a)
        {
            angle = a;
        }
    }

    public struct Rule
    {
        public string name;
        public float strength;

        public Rule(string n, float s)
        {
            name = n;
            strength = s;
        }
    }
}
