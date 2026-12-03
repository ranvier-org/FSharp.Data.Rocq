module Build.Program

open System
open System.IO
open Ranvier.Build
open Ranvier.Build.Recipes
open Ranvier.Build.Tui

let tools = stage "restore tools" { cmd $"dotnet tool restore" }

let npm =
    if OperatingSystem.IsWindows () then
        cmd $"cmd.exe /d /c npm ci --no-audit --no-fund"
    else
        cmd $"npm ci --no-audit --no-fund"

let npx (args: string list) =
    if OperatingSystem.IsWindows () then
        cmd $"cmd.exe /d /c npx {args}"
    else
        cmd $"npx {args}"

let client =
    stage "build navigator client" {
        tools

        stage "compile Fickl client" {
            let flags =
                if String.IsNullOrEmpty (Environment.GetEnvironmentVariable ("CI")) then
                    []
                else
                    [ "--noPackageCache" ]

            cmd $"dotnet fickl navigator/Rocq.Navigator.Client --outDir navigator/Rocq.Navigator.Client/generated --noCache {flags}"
        }

        stage "bundle client" {
            workdir "navigator/Rocq.Navigator.Client"
            npm

            npx
                [
                    "esbuild"
                    "main.js"
                    "--bundle"
                    "--minify"
                    "--format=esm"
                    "--outfile=../Nacara.Plugin.Rocq/assets/navigator.js"
                ]
        }
    }

let format =
    Dotnet.Stages.fantomas
        {
            Root = Directory.GetCurrentDirectory ()
            Paths = [ "Build"; "src"; "tests"; "samples"; "navigator"; "docs/site" ]
            BatchMaxChars = Dotnet.DefaultBatchMaxChars
        }

let libraryTests =
    stage "library tests" { cmd $"dotnet run -c Release --project tests/FSharp.Data.Rocq.Tests" }

let navigatorTests =
    stage "navigator tests" { cmd $"dotnet run -c Release --project navigator/Rocq.Navigator.Tests" }

let docs =
    stage "strict documentation" { cmd $"dotnet run --project docs/site -- build --strict" }

let browserDeps =
    stage "browser dependencies" {
        workdir "navigator/browser"
        npm
        npx [ "playwright"; "install"; "--with-deps"; "chromium" ]
    }

let demo =
    stage "build demo site" {
        workdir "navigator/browser"
        cmd $"node build-site.mjs --strict"
    }

let browser =
    stage "browser acceptance" {
        workdir "navigator/browser"
        npx [ "playwright"; "test" ]
    }

let pack =
    stage "pack libraries and plugin" {
        for project in
            [
                "src/FSharp.Data.Rocq"
                "navigator/Rocq.Navigator.Shared"
                "navigator/Nacara.Plugin.Rocq"
            ] do
            cmd $"dotnet pack {project} -c Release -o artifacts -p:ContinuousIntegrationBuild=true"
    }

[<EntryPoint>]
let main argv =
    runCli argv {
        cliName "build.sh"
        description "Build and verify FSharp.Data.Rocq and the Rocq Navigator"
        tui
        command "tools" { tools }

        command "build" {
            client
            stage "build solution" { cmd $"dotnet build FSharp.Data.Rocq.slnx -c Release" }
        }

        command "client" { client }

        command "format" {
            tools
            format
        }

        command "test" {
            libraryTests
            navigatorTests
        }

        command "library-tests" { libraryTests }
        command "navigator-tests" { navigatorTests }
        command "browser-deps" { browserDeps }
        command "demo" { demo }
        command "browser-tests" { browser }

        command "docs" {
            client
            docs
        }

        command "docs-site" { docs }
        command "pack-artifacts" { pack }

        command "check-release-tag" {
            stage "verify release tag matches package version" {
                let! tag = Arg.string "tag"

                proc {
                    let! version =
                        cmd $"dotnet msbuild src/FSharp.Data.Rocq -getProperty:Version"
                        |> Proc.text

                    if tag <> "v" + version.Trim () then
                        failwith (
                            "Tag "
                            + tag
                            + " does not match package version "
                            + version.Trim ()
                        )
                }
            }
        }

        command "publish-artifacts" {
            stage "push previously packaged NuGet artifacts" {
                let! dry = Opt.flag "--dry-run"

                proc {
                    let! ctx = Proc.context

                    let files =
                        Directory.GetFiles (Path.Combine (ctx.WorkDir, "artifacts"), "*.nupkg")
                        |> Array.sort

                    if Array.isEmpty files then
                        failwith "No NuGet artifacts to publish."

                    for file in files do
                        if dry then
                            ctx.WriteLine (Path.GetFileName file)
                        else
                            let key = Environment.GetEnvironmentVariable "NUGET_API_KEY"

                            if String.IsNullOrWhiteSpace key then
                                failwith "NUGET_API_KEY is required for publishing."

                            do!
                                Cmd.exec
                                    "dotnet"
                                    [
                                        "nuget"
                                        "push"
                                        file
                                        "--source"
                                        "https://api.nuget.org/v3/index.json"
                                        "--skip-duplicate"
                                        "--api-key"
                                    ]
                                |> Cmd.secretArg key
                                |> Proc.run
                }
            }
        }

        command "pack" {
            client
            pack
        }

        command "ci" {
            client
            libraryTests
            browserDeps
            demo
            docs
            navigatorTests
            browser
            pack
        }

        command "fixtures" {
            command "library" { Fixtures.library }
            command "navigator" { Fixtures.navigator }
            command "example" { Fixtures.example }
        }
    }
