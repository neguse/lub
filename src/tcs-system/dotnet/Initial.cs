namespace TinySystem;

// Stands in front of a method of a library, or of its whole class: an initial value may call it. Only tcs reads it.
[System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method)]
sealed class InitialAttribute : System.Attribute
{
}
