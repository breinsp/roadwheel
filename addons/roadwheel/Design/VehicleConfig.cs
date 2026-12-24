#nullable enable
namespace Roadwheel;

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Godot;

/// <summary>
/// Blueprints as JSON files. A file names a <c>style</c> and only what differs from the preset of
/// that style, down to the place of every wheel. See docs/config.md.
/// </summary>
public static class VehicleConfig {
  private static readonly JsonSerializerOptions _options = new() {
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true,
    IgnoreReadOnlyProperties = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    // A misspelled name is an error, not a setting that silently does nothing.
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase), new Vector2Converter(), new Vector3Converter(), new ColorConverter() },
  };

  /// <summary>Reads a file, from <c>res://</c>, <c>user://</c> or anywhere.</summary>
  /// <exception cref="FormatException">The file is missing or wrong; the message says where.</exception>
  public static Blueprint Load(string path) {
    using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
      ?? throw new FormatException($"{path}: {FileAccess.GetOpenError()}");
    try {
      return Parse(file.GetAsText());
    }
    catch (FormatException e) {
      throw new FormatException($"{path}: {e.Message}", e);
    }
  }

  /// <exception cref="FormatException">The text is not a vehicle that can stand and drive.</exception>
  public static Blueprint Parse(string json) {
    try {
      // For the line numbers in its messages, and to catch wrong names.
      var alone = JsonSerializer.Deserialize<Blueprint>(json, _options) ?? throw new FormatException("The file is empty.");
      var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
      var given = JsonNode.Parse(json, documentOptions: options)!.AsObject();
      if (!given.ContainsKey("style")) { throw new FormatException("\"style\" is missing: " + string.Join(", ", Enum.GetNames<BodyStyle>().Select(n => n.ToLowerInvariant())) + "."); }
      var preset = JsonSerializer.SerializeToNode(Garage.All.First(b => b.Style == alone.Style), _options)!.AsObject();
      foreach (var (name, value) in given) {
        preset[name] = value?.DeepClone();
      }
      var blueprint = preset.Deserialize<Blueprint>(_options)!;
      blueprint.Build();
      return blueprint;
    }
    catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException) {
      throw new FormatException(e.Message, e);
    }
  }

  /// <summary>The blueprint as a file with every setting in it.</summary>
  public static string Write(Blueprint blueprint) => JsonSerializer.Serialize(blueprint, _options);

  private static float[] Numbers(ref Utf8JsonReader reader, int count) {
    var numbers = JsonSerializer.Deserialize<float[]>(ref reader);
    return numbers?.Length == count ? numbers : throw new JsonException($"Expected {count} numbers in brackets.");
  }

  private static void Write(Utf8JsonWriter writer, params float[] numbers) {
    writer.WriteStartArray();
    foreach (var number in numbers) { writer.WriteNumberValue(number); }
    writer.WriteEndArray();
  }

  private sealed class Vector2Converter : JsonConverter<Vector2> {
    public override Vector2 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) {
      var n = Numbers(ref reader, 2);
      return new Vector2(n[0], n[1]);
    }

    public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options) => VehicleConfig.Write(writer, value.X, value.Y);
  }

  private sealed class Vector3Converter : JsonConverter<Vector3> {
    public override Vector3 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) {
      var n = Numbers(ref reader, 3);
      return new Vector3(n[0], n[1], n[2]);
    }

    public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options) => VehicleConfig.Write(writer, value.X, value.Y, value.Z);
  }

  /// <summary>"paint" is no color of its own (alpha 0) but the vehicle's.</summary>
  private sealed class ColorConverter : JsonConverter<Color> {
    public override Color Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) {
      var text = reader.GetString() ?? "";
      if (text == "paint") { return default; }
      return Color.HtmlIsValid(text) ? new Color(text) : throw new JsonException($"\"{text}\" is no color like \"#4a5d23\".");
    }

    public override void Write(Utf8JsonWriter writer, Color value, JsonSerializerOptions options) => writer.WriteStringValue(value.A > 0f ? "#" + value.ToHtml(value.A < 1f) : "paint");
  }
}
