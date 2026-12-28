import { createHash } from "node:crypto";
import { cpSync, readFileSync, writeFileSync } from "node:fs";
import linker from "@angular/compiler-cli/linker/babel";
import { transformAsync } from "@babel/core";
import { build } from "esbuild";
import { icons } from "lucide";

const out = "src/Host/wwwroot/";
cpSync("client/public", out, { recursive: true });
cpSync("node_modules/@fontsource-variable/inter/files/inter-latin-wght-normal.woff2", out + "inter.woff2");
for (const lib of ["lucide", "@fontsource-variable/inter"])
  cpSync(`node_modules/${lib}/LICENSE`, out + lib.split("/").at(-1) + ".txt");
const names =
  "House Heart Star Bell Settings Mic Plus ChevronDown ChevronRight ChevronLeft Columns3 ShoppingBasket CalendarDays Wrench Trophy Circle CircleDashed CircleCheck Check Clock3 UsersRound Ellipsis AirVent Sprout Trash2 Shirt PawPrint Utensils SlidersHorizontal X ArrowLeft Wallet Lock Inbox Camera WifiOff CalendarClock Repeat2 Zap Monitor Speaker MicOff Send RefreshCw Award Sun Moon ListChecks Volume2 UserRound".split(
    " ",
  );
const paths = names.map((name) => {
  const svg = icons[name]
    .map(
      ([tag, attrs]) =>
        `<${tag} ${Object.entries(attrs)
          .map(([k, v]) => `${k}="${v}"`)
          .join(" ")}/>`,
    )
    .join("");
  return `<symbol id="${name}" viewBox="0 0 24 24">${svg}</symbol>`;
});
writeFileSync(out + "icons.svg", `<svg xmlns="http://www.w3.org/2000/svg">${paths.join("")}</svg>`);
await build({
  plugins: [
    {
      name: "angular-linker",
      setup(builder) {
        builder.onLoad({ filter: /\.mjs$/ }, async ({ path }) => {
          const source = readFileSync(path, "utf8");
          if (!source.includes("ɵɵngDeclare")) return;
          const result = await transformAsync(source, {
            filename: path,
            configFile: false,
            babelrc: false,
            plugins: [linker],
          });
          return { contents: result.code, loader: "js" };
        });
      },
    },
  ],
  entryPoints: ["dist/main.js"],
  outfile: out + "app.js",
  bundle: true,
  minify: true,
  format: "esm",
  target: "es2022",
});
const hash = createHash("sha256");
for (const file of ["app.js", "styles.css", "icons.svg", "house.svg", "index.html", "sw.js"])
  hash.update(readFileSync(out + file));
writeFileSync(
  out + "sw.js",
  readFileSync(out + "sw.js", "utf8").replace("__BUILD__", hash.digest("hex").slice(0, 16)),
);
