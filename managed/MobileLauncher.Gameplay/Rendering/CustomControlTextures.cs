using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;

namespace MobileJoystick;

internal static class CustomControlTextures
{
	private const string Prefix = "data:image/png;base64,";
	private const int MaxBytes = 128 * 1024;
	private sealed class Entry
	{
		internal Asset<Texture2D> Asset;
		internal ulong LastUsed;
		internal Color[] Pixels;
	}

	// Layouts retain the profile string, so drawing never hashes the PNG payload.
	private static readonly Dictionary<string, Entry> textures = new(ReferenceEqualityComparer.Instance);
	private static ulong lastCleanup;

	private static Asset<Texture2D> Load(string uri)
	{
		if (uri.Length > Prefix.Length + (MaxBytes + 2) / 3 * 4 || !uri.StartsWith(Prefix, StringComparison.Ordinal))
			return null;
		try {
			byte[] png = Convert.FromBase64String(uri[Prefix.Length..]);
			if (png.Length is < 33 or > MaxBytes
				|| BinaryPrimitives.ReadUInt64BigEndian(png) != 0x89504e470d0a1a0a
				|| BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(8)) != 13
				|| BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(12)) != 0x49484452
				|| BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16)) is < 1 or > 256
				|| BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20)) is < 1 or > 256)
				return null;
			using var stream = new MemoryStream(png, false);
			return Main.Assets.CreateUntracked<Texture2D>(stream, ".png", AssetRequestMode.ImmediateLoad);
		}
		catch (Exception error) {
			MobileControlsSession.Logger.Warn("Could not decode the custom control PNG", error);
			return null;
		}
	}

	internal static bool CanLoad(string uri)
	{
		using var decoded = Load(uri);
		return decoded?.Value != null;
	}

	private static Entry Ensure(string uri)
	{
		ulong frame = Main.GameUpdateCount;
		if (frame - lastCleanup > 120) {
			foreach (var pair in textures.Where(pair => frame - pair.Value.LastUsed > 120).ToArray()) {
				pair.Value.Asset?.Dispose();
				textures.Remove(pair.Key);
			}
			lastCleanup = frame;
		}
		if (!textures.TryGetValue(uri, out Entry entry))
			textures.Add(uri, entry = new Entry { Asset = Load(uri) });
		entry.LastUsed = frame;
		return entry;
	}

	// RAL's useTextureAlphaHitTest: only opaque artwork captures the finger.
	// A texture that cannot decode keeps the full control bounds.
	internal static bool AlphaHit(string uri, Vector2 uv)
	{
		if (string.IsNullOrEmpty(uri) || !float.IsFinite(uv.X) || !float.IsFinite(uv.Y)
			|| uv.X < 0 || uv.Y < 0 || uv.X > 1 || uv.Y > 1) return true;
		Entry entry = Ensure(uri);
		Texture2D texture = entry.Asset?.Value;
		if (texture == null) return true;
		if (entry.Pixels == null) {
			entry.Pixels = new Color[texture.Width * texture.Height];
			texture.GetData(entry.Pixels);
		}
		int x = Math.Min(texture.Width - 1, (int)(uv.X * texture.Width));
		int y = Math.Min(texture.Height - 1, (int)(uv.Y * texture.Height));
		return entry.Pixels[y * texture.Width + x].A > 0;
	}

	internal static bool Draw(SpriteBatch batch, string uri, Vector2 center, Vector2 bounds, Color color, float rotation = 0, bool stretch = false)
	{
		if (string.IsNullOrEmpty(uri)) return false;
		Texture2D texture = Ensure(uri).Asset?.Value;
		if (texture == null) return false;
		Vector2 scale = bounds / new Vector2(texture.Width, texture.Height);
		if (!stretch) scale = new Vector2(Math.Min(scale.X, scale.Y));
		batch.Draw(texture, center, null, color, MathHelper.ToRadians(rotation),
			new Vector2(texture.Width, texture.Height) * .5f, scale, SpriteEffects.None, 0);
		return true;
	}

	internal static void Unload()
	{
		foreach (Entry entry in textures.Values) entry.Asset?.Dispose();
		textures.Clear();
		lastCleanup = 0;
	}
}
