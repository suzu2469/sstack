import { serve } from "@hono/node-server";
import { startOutboxRelay } from "../messaging/outbox-relay";
import { createSystem } from "./app";

const system = createSystem();
const port = Number(process.env["PORT"] ?? 3000);
serve({ fetch: system.app.fetch, port });

// アウトボックスを定期的に配信する（ルール15）
startOutboxRelay(system.outboxes, system.handlers, {
  intervalMs: 500,
  onError: (error) => console.error("アウトボックスの配信に失敗しました。次回もう一度配信します", error),
});

console.log(`http://localhost:${port} で起動しました`);
