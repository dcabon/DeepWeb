namespace DeepWeb.Core.Entities;

/// <summary>
/// Oznacza właściwość z sekretem (klucz API, token). Historia zmian zapisuje tylko fakt zmiany, bez wartości.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SensitiveAttribute : Attribute;
