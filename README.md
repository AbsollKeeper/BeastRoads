# Beast Roads

A BepInEx mod for Valheim, an add-on for Beastkeeper: tamed lox, bears and asksvin pull carts, and road signs linked by stone roads send the animal with its loaded cart to another sign on its own.

Mod para Valheim (BepInEx), complemento do Beastkeeper: lox, ursos e asksvin domados puxam carroças, e placas ligadas por estradas de pedra mandam o animal com a carroça carregada sozinho para outra placa.

For players, see [package/README.md](package/README.md). That file is also the Thunderstore page.
Para jogadores, veja [package/README.md](package/README.md).

## Building

`sh build.sh` compiles `src/*.cs` against the game's assemblies and installs the dll into `BepInEx/plugins/BeastRoads/` (`sh build.sh nocopy` only compiles). Then `powershell -File pack.ps1` builds `dist/BeastRoads-<version>.zip` from `package/`.

## License

MIT
