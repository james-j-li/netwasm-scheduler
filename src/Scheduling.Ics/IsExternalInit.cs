// netstandard2.1 predates init-only setters; the compiler needs this type to exist to emit records.
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit
{
}
