module Build.Fixtures

open System
open System.IO
open System.Text.RegularExpressions
open Ranvier.Build

let private crlf (lines: string list) =
    String.concat "\r\n" lines + "\r\n"

let private compile (directory: string) (projectName: string) (names: string list) (extra: string -> string list) =
    stage "compile fixtures" {
        workdir directory

        for name in names do
            cmd $"rocq compile -Q theories {projectName} {extra name} theories/{name}.v"

        proc {
            let! ctx = Proc.context

            for path in Directory.EnumerateFiles (Path.Combine (ctx.WorkDir, "theories"), ".*.aux") do
                File.Delete path
        }
    }

let example =
    compile "docs/site/example" "Tally" [ "Core"; "Laws"; "Prose" ] (fun _ -> [])

let navigator =
    let directory = "navigator/Rocq.Navigator.Tests/fixtures"

    stage "navigator fixtures" {
        workdir directory

        proc {
            let! ctx = Proc.context

            File.WriteAllText (
                Path.Combine (ctx.WorkDir, "theories/Other.v"),
                crlf
                    [
                        "(** Doc with CRLF ends: µ."
                        "    Second line. *)"
                        "Definition other_def (n : nat) : nat := n."
                        ""
                        "Lemma other_lemma :"
                        "  (* µ inside *) other_def 1 = 1."
                        "Proof."
                        "  reflexivity."
                        "Qed."
                    ]
            )
        }

        compile "." "Fixture" [ "Other"; "Guide"; "Long"; "Args" ] (fun _ -> [])
    }

let library =
    stage "library fixtures" {
        workdir "tests/FSharp.Data.Rocq.Tests/fixtures"

        proc {
            let! ctx = Proc.context

            File.WriteAllText (
                Path.Combine (ctx.WorkDir, "theories/Crlf.v"),
                crlf
                    [
                        "From Fixture Require Import Base."
                        ""
                        "(** Doc with CRLF ends: µ. *)"
                        "Definition crlf_def := base_id 1."
                        ""
                        "Lemma crlf_lemma : crlf_def = crlf_def."
                        "Proof."
                        "  reflexivity."
                        "Qed."
                    ]
            )

            let! version = cmd $"rocq --print-version" |> Proc.text
            File.WriteAllText (Path.Combine (ctx.WorkDir, "rocq-version.txt"), version.Trim().Split(' ')[0] + "\n")

            Directory.CreateDirectory (Path.Combine (ctx.WorkDir, "oracle"))
            |> ignore
        }

        compile "." "Fixture" [ "Base"; "Kitchen"; "Crlf" ] (fun name -> [ "-time-file"; $"oracle/{name}.time" ])

        proc {
            let! ctx = Proc.context

            for path in Directory.EnumerateFiles (Path.Combine (ctx.WorkDir, "oracle"), "*.time") do
                let content =
                    Regex.Replace (File.ReadAllText (path), @" [0-9.]+ secs \(.*\)$", "", RegexOptions.Multiline)

                File.WriteAllText (path, content)

            let! lines = cmd $"rocq dep -f _CoqProject" |> Proc.lines

            let deps =
                lines
                |> Seq.filter (fun line -> Regex.IsMatch (line, @"^theories.*\.vo "))
                |> Seq.map (fun line -> Regex.Replace (line, " /[^ ]*", ""))
                |> String.concat "\n"

            if String.IsNullOrEmpty deps then
                failwith "rocq dep produced no fixture dependencies"

            File.WriteAllText (Path.Combine (ctx.WorkDir, "rocqdep.txt"), deps + "\n")

            for pattern in [ "*.vo"; "*.vok"; "*.vos" ] do
                for path in Directory.EnumerateFiles (Path.Combine (ctx.WorkDir, "theories"), pattern) do
                    File.Delete path
        }
    }
