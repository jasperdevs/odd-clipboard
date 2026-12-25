using System.Text;

namespace OddClipboard.Commands;

/// <summary>Lets a shell finish the names of commands and options. Made from the list of commands, so nothing is missing.</summary>
internal static class Completions
{
    public static string? For(string shell) => shell switch
    {
        "powershell" or "pwsh" => PowerShell(),
        "bash" => Bash(),
        "zsh" => Zsh(),
        "fish" => Fish(),
        _ => null
    };

    private static IEnumerable<Option> OptionsOf(Command command) => command.Options.Append(CommandLine.Everywhere[0]);

    /// <summary>The words that can follow a command.</summary>
    private static IEnumerable<string> WordsOf(Command command) => command.Name switch
    {
        "settings" => SettingName.All.Select(one => one.Name).Concat(["export", "import", "reset"]),
        "change" => Transforms.All.Select(one => one.Id),
        "completions" => ["powershell", "bash", "zsh", "fish"],
        "help" => CommandLine.All.Select(one => one.Name),
        "get" or "copy" or "paste" or "pin" or "unpin" or "delete" or "edit" or "ungroup" or "open-link" or "open-folder" => ["newest"],
        "open" => ["settings", "snippets"],
        _ => []
    };

    private static string PowerShell()
    {
        static string Quote(string text) => "'" + text.Replace("'", "''") + "'";
        var text = new StringBuilder("# Completions for oddclipboard\nRegister-ArgumentCompleter -Native -CommandName oddclipboard -ScriptBlock {\n    param($word, $line, $at)\n    $commands = [ordered]@{\n");
        foreach (var command in CommandLine.All)
            text.Append($"        {Quote(command.Name)} = @({Quote(command.About)}, {string.Join(", ", WordsOf(command).Concat(OptionsOf(command).Select(one => "--" + one.Name)).Select(Quote))})\n");
        return text.Append("""
                }
                $typed = @($line.CommandElements | Select-Object -Skip 1 | ForEach-Object { "$_" })
                if ($typed.Count -eq 0 -or ($typed.Count -eq 1 -and $word)) {
                    $commands.Keys | Where-Object { $_ -like "$word*" } | ForEach-Object { [System.Management.Automation.CompletionResult]::new($_, $_, 'ParameterValue', $commands[$_][0]) }
                } elseif ($commands.Contains($typed[0])) {
                    $commands[$typed[0]] | Select-Object -Skip 1 | Where-Object { $_ -like "$word*" } | ForEach-Object { [System.Management.Automation.CompletionResult]::new($_, $_, 'ParameterValue', $_) }
                }
            }

            """.ReplaceLineEndings("\n")).ToString();
    }

    private static string Bash()
    {
        var text = new StringBuilder("# Completions for oddclipboard\n_oddclipboard() {\n    local word=${COMP_WORDS[COMP_CWORD]} words\n    if [ \"$COMP_CWORD\" -eq 1 ]; then\n        words=\"");
        text.Append(string.Join(' ', CommandLine.All.Select(one => one.Name))).Append("\"\n    else\n        case ${COMP_WORDS[1]} in\n");
        foreach (var command in CommandLine.All)
            text.Append($"        {command.Name}) words=\"{string.Join(' ', WordsOf(command).Concat(OptionsOf(command).Select(one => "--" + one.Name)))}\" ;;\n");
        return text.Append("        esac\n    fi\n    COMPREPLY=($(compgen -W \"$words\" -- \"$word\"))\n}\ncomplete -o default -F _oddclipboard oddclipboard\n").ToString();
    }

    private static string Zsh()
    {
        static string Quote(string text) => "'" + text.Replace("'", "'\\''").Replace(":", "\\:") + "'";
        static string Pair(string name, string about) => Quote(name).TrimEnd('\'') + ":" + Quote(about)[1..];
        var text = new StringBuilder("#compdef oddclipboard\n# Completions for oddclipboard\n_oddclipboard() {\n    local -a words\n    if (( CURRENT == 2 )); then\n        words=(\n");
        foreach (var command in CommandLine.All)
            text.Append($"            {Pair(command.Name, command.About)}\n");
        text.Append("        )\n    else\n        case $words[2] in\n".Replace("$words[2]", "${(Q)${(z)BUFFER}[2]}"));
        foreach (var command in CommandLine.All)
        {
            text.Append($"        {command.Name}) words=(");
            text.Append(string.Join(' ', WordsOf(command).Select(Quote).Concat(OptionsOf(command).Select(one => Pair("--" + one.Name, one.About)))));
            text.Append(") ;;\n");
        }

        return text.Append("        esac\n    fi\n    _describe oddclipboard words\n    _files\n}\n(( $+functions[compdef] )) || { autoload -Uz compinit && compinit }\ncompdef _oddclipboard oddclipboard\n").ToString();
    }

    private static string Fish()
    {
        static string Quote(string text) => "'" + text.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
        var text = new StringBuilder("# Completions for oddclipboard\n");
        text.Append("complete -c oddclipboard -n __fish_use_subcommand -f\n"); // a command comes first, not a file
        foreach (var command in CommandLine.All)
        {
            text.Append($"complete -c oddclipboard -n __fish_use_subcommand -a {command.Name} -d {Quote(command.About)}\n");
            string when = $"-n '__fish_seen_subcommand_from {command.Name}'";
            if (WordsOf(command).ToArray() is { Length: > 0 } words)
                text.Append($"complete -c oddclipboard {when} -a {Quote(string.Join(' ', words))}\n");
            foreach (var option in OptionsOf(command))
                text.Append($"complete -c oddclipboard {when} -l {option.Name}{(option.Short is { } letter ? " -s " + letter : "")}{(option.Value is null ? "" : " -r")} -d {Quote(option.About)}\n");
        }

        return text.ToString();
    }
}
