import http from "node:http";
import { readFile } from "node:fs/promises";

const files = new Map([
  ["/", ["index.html", "text/html"]],
  ["/index.html", ["index.html", "text/html"]],
  ["/config.json", ["config.json", "application/json"]],
  ["/page.js", ["page.js", "text/javascript"]],
  ["/recovery.mjs", ["recovery.mjs", "text/javascript"]],
  ["/reset.css", ["reset.css", "text/css"]]
]);

const server = http.createServer(async (request, response) => {
  const file = files.get(request.url);
  if (request.method !== "GET" || !file) {
    response.writeHead(404).end();
    return;
  }

  try {
    const body = await readFile(new URL("./public/" + file[0], import.meta.url));
    response.writeHead(200, { "Content-Type": file[1], "Cache-Control": "no-store" }).end(body);
  } catch {
    response.writeHead(500).end();
  }
});

server.on("error", error => {
  console.error(error.code === "EADDRINUSE"
    ? "Port 3000 is already in use. Check http://localhost:3000/ for the HawkNet portal."
    : error.message);
  process.exitCode = 1;
});

server.listen(3000, "127.0.0.1", () => {
  console.log("HawkNet reset portal is running at http://localhost:3000/");
  console.log("Keep this window open during testing. Close it to stop the portal.");
});
