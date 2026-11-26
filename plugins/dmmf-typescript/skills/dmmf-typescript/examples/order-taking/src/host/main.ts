import { serve } from "@hono/node-server";
import { createApp } from "./app";

const port = Number(process.env["PORT"] ?? 3000);
serve({ fetch: createApp().fetch, port });
console.log(`http://localhost:${port} で起動しました`);
