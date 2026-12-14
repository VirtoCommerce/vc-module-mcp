// The answer of GET api/mcp/setup that Agent setup shows, while the page is open. A role's blade shows its part of the same
// answer, so a save in either blade reloads the one answer both show.
import { ref } from "vue";
import type { McpSetup } from "./api";

export const agentSetup = ref<McpSetup>();
