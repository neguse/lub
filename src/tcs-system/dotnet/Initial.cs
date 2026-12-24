namespace TinySystem;

// Stands in front of a method or an operator of a library, or of its whole type: an initial value may call it. Only tcs reads it.
[System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct | System.AttributeTargets.Method)]
sealed class InitialAttribute : System.Attribute
{
}
