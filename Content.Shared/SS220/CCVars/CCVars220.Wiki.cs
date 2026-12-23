using Robust.Shared.Configuration;

namespace Content.Shared.SS220.CCVars;

public sealed partial class CCVars220
{
    /// <summary>
    /// Cvar indicates that the server is running to generate data for the wiki.
    /// Shutdowns the server after the generation is completed
    /// </summary>
    public static readonly CVarDef<bool> GenerateWikiDataRun =
        CVarDef.Create("autogen.generate_wiki_data_run", false, CVar.SERVER | CVar.SERVERONLY);

    /// <summary>
    /// Physical output root shared by exporters. Relative paths are resolved from the process working directory.
    /// An empty value uses server UserData. Each exporter appends its own subdirectory.
    /// </summary>
    public static readonly CVarDef<string> GenerateWikiDataOutputPath =
        CVarDef.Create("autogen.generate_wiki_data_output_path", "", CVar.SERVER | CVar.SERVERONLY);

    public static readonly CVarDef<string> ChemicalsJsonSavePath =
        CVarDef.Create("autogen.chemicals_json_save_path", "chemicals_prototypes", CVar.SERVER | CVar.SERVERONLY);

    public static readonly CVarDef<string> ReactionsJsonSavePath =
        CVarDef.Create("autogen.reactions_json_save_path", "reactions_prototypes", CVar.SERVER | CVar.SERVERONLY);
}
