{
  description = "nscramble dev shell";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixpkgs-unstable";

  outputs =
    { nixpkgs, ... }:
    let
      forAllSystems = nixpkgs.lib.genAttrs [
        "aarch64-darwin"
        "x86_64-linux"
      ];
    in
    {
      devShells = forAllSystems (
        system:
        let
          pkgs = nixpkgs.legacyPackages.${system};
        in
        {
          # NoCC: keep the platform's own toolchain (Xcode on macOS; on x86_64-linux, which is WSL, the
          # Windows Swift/MSVC/.NET toolchains called through interop) instead of the nix stdenv one.
          default = pkgs.mkShellNoCC {
            packages =
              with pkgs;
              [ just ]
              ++ lib.optionals stdenv.hostPlatform.isDarwin [
                bun
                xcodegen
              ]
              ++ lib.optionals stdenv.hostPlatform.isLinux [
                curl
                python3
              ];
          };
        }
      );
    };
}
