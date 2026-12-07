
// A stand-in for the Ulid type of the consuming project (System.Ulid of the Ulid package): the generated code calls
// Ulid.Parse(text) and ToString(), and the analyzer accepts the type by its name System.Ulid. The integration project
// has no Ulid package.
namespace System
{
    public readonly struct Ulid : IEquatable<Ulid>
    {
        private readonly string _text;
        private Ulid(string text) { _text = text; }
        public static Ulid Parse(string text) => new Ulid(text);
        public override string ToString() => _text;
        public bool Equals(Ulid other) => _text == other._text;
        public override bool Equals(object? obj) => obj is Ulid other && Equals(other);
        public override int GetHashCode() => _text?.GetHashCode() ?? 0;
    }
}
