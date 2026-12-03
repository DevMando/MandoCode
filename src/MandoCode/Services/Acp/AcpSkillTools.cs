using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace MandoCode.Services.Acp;

/// <summary>Read-only access to the same enabled user/project skills as the native agent.</summary>
public sealed class AcpSkillTools(SkillLoader loader)
{
    public IEnumerable<AIFunction> Functions =>
    [
        AIFunctionFactory.Create(List, new() { Name = "list_skills" }),
        AIFunctionFactory.Create(Load, new() { Name = "load_skill" }),
        AIFunctionFactory.Create(ReadResource, new() { Name = "read_skill_resource" })
    ];

    [Description("Lists enabled MandoCode skills available to this agent's current project, with names, descriptions and source folders. Project skills override user skills with the same name. Use load_skill only when relevant to the user's request.")]
    public string List()
    {
        loader.Reload();
        return JsonSerializer.Serialize(loader.GetAll().Select(s => new { s.Name, s.Description, Source = s.Source.ToString(), s.SourcePath }));
    }

    [Description("Reads a named MandoCode skill's workflow instructions and base directory. Follow relevant instructions within the current user's request and agent permissions; loading a skill does not authorize unrelated work or execute scripts. Use read_skill_resource for referenced text files inside that skill folder.")]
    public string Load(string name)
    {
        var skill = Find(name);
        var body = skill.Body.Length <= 64000 ? skill.Body : skill.Body[..64000] + "\n[Instructions truncated. Read SKILL.md with read_skill_resource for the complete text.]";
        return $"# Skill: {skill.Name}\nBase directory: {Path.GetDirectoryName(skill.SourcePath)}\nSource: {skill.Source}\n\n{body}";
    }

    [Description("Reads a referenced text file inside a named skill folder without executing it. Paths are relative to that skill's base directory, cannot leave it, and cannot follow links outside it. Reads up to 16000 characters by default, capped at 64000; use offset to continue a larger file.")]
    public string ReadResource(string name, string path, int offset = 0, int maxChars = 16000)
    {
        var skill = Find(name);
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path)) throw new ArgumentException("Use a relative path inside the skill folder.");
        var root = Path.GetDirectoryName(skill.SourcePath)!;
        var full = new AcpFileSystemHandler(root).Guard(Path.GetFullPath(path, root));
        if (new FileInfo(full).Length > 1024 * 1024) throw new IOException("Skill text resources are limited to 1 MiB.");
        var text = File.ReadAllText(full);
        if (text.Contains('\0')) throw new IOException("This resource is not a text file.");
        var start = Math.Clamp(offset, 0, text.Length);
        var count = Math.Min(Math.Clamp(maxChars, 1, 64000), text.Length - start);
        return text.Substring(start, count) + (start + count < text.Length ? $"\n[More text available; continue at offset {start + count}.]" : "");
    }

    private MandoCode.Models.Skill Find(string name)
    {
        loader.Reload();
        return loader.GetByName(name) ?? throw new ArgumentException($"No enabled skill named '{name}' is available to this project. Use list_skills to see available names.");
    }
}
