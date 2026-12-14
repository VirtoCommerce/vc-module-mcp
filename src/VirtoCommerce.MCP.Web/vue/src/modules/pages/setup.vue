<template>
  <VcBlade
    :title="$t('MCP.SETUP.TITLE')"
    :toolbar-items="bladeToolbar"
    :loading="loading"
    width="50%"
  >
    <VcContainer>
      <div
        v-if="agentSetup"
        class="mcp-setup"
      >
        <VcCard :header="$t('MCP.SETUP.ROLES')">
          <div class="mcp-setup__card">
            <!-- a table on desktop; on a phone each role is a card with its fields labelled -->
            <div
              class="mcp-setup__roles"
              role="table"
            >
              <div
                class="mcp-setup__role mcp-setup__role--head"
                role="row"
              >
                <span role="columnheader">{{ $t("MCP.SETUP.ROLE") }}</span>
                <span role="columnheader">{{ $t("MCP.SETUP.MODULE") }}</span>
                <span role="columnheader">{{ $t("MCP.SETUP.PERMISSIONS") }}</span>
                <span role="columnheader">{{ $t("MCP.SETUP.TOOLS") }}</span>
                <span role="columnheader">{{ $t("MCP.SETUP.STATE") }}</span>
                <span role="columnheader">{{ $t("MCP.SETUP.HOLDERS") }}</span>
                <span role="columnheader" />
              </div>
              <div
                v-for="role in agentSetup.roles"
                :key="role.id"
                class="mcp-setup__role mcp-setup__role--item"
                :class="{ 'mcp-setup__role--active': role.id === activeChildParam }"
                role="row"
                @click="openRole(role)"
              >
                <div
                  class="mcp-setup__name"
                  role="cell"
                >
                  <!-- the name of a role to create can be changed, for one the platform refuses as taken -->
                  <div
                    v-if="canRename(role)"
                    @click.stop
                  >
                    <VcInput
                      :model-value="nameOf(role)"
                      size="small"
                      :aria-label="$t('MCP.SETUP.NAME')"
                      :disabled="creating"
                      :error-message="failureOf(role)"
                      :hint="results[role.id]?.succeeded ? $t('MCP.SETUP.CREATED') : undefined"
                      @update:model-value="(value) => rename(role, value)"
                    />
                  </div>
                  <template v-else>
                    <span class="mcp-setup__strong">{{ role.name }}</span>
                    <span
                      v-if="results[role.id]?.succeeded"
                      class="mcp-setup__created"
                      >{{ $t("MCP.SETUP.CREATED") }}</span
                    >
                  </template>
                </div>
                <span
                  class="mcp-setup__cell"
                  role="cell"
                  :data-label="$t('MCP.SETUP.MODULE')"
                  >{{ role.moduleId }}</span
                >
                <span
                  class="mcp-setup__cell"
                  role="cell"
                  :data-label="$t('MCP.SETUP.PERMISSIONS')"
                  >{{ role.permissions.length }}</span
                >
                <span
                  class="mcp-setup__cell"
                  role="cell"
                  :data-label="$t('MCP.SETUP.TOOLS')"
                  >{{ role.tools.length }}</span
                >
                <div
                  class="mcp-setup__cell mcp-setup__state"
                  role="cell"
                  :data-label="$t('MCP.SETUP.STATE')"
                >
                  <VcStatus
                    class="mcp-setup__dot"
                    :variant="roleStateVariant(role.state)"
                    dot
                  />
                  <div class="mcp-setup__lines">
                    <span v-if="!role.state">{{ $t("MCP.SETUP.NOT_SHOWN") }}</span>
                    <span v-else-if="role.state === 'missing'">{{ $t("MCP.SETUP.MISSING") }}</span>
                    <template v-else>
                      <span
                        v-for="platformRole in role.platformRoles"
                        :key="platformRole.id"
                        >{{ platformRoleState(platformRole) }}</span
                      >
                    </template>
                  </div>
                </div>
                <div
                  class="mcp-setup__cell mcp-setup__lines"
                  role="cell"
                  :data-label="$t('MCP.SETUP.HOLDERS')"
                >
                  <span
                    v-for="platformRole in role.platformRoles"
                    :key="platformRole.id"
                    >{{ $t("MCP.SETUP.HOLDER_COUNT", { role: platformRole.name, count: platformRole.holderCount }) }}</span
                  >
                  <span v-if="!role.platformRoles.length">—</span>
                </div>
                <div
                  class="mcp-setup__open"
                  role="cell"
                >
                  <VcButton
                    variant="ghost"
                    size="icon-sm"
                    icon="lucide-chevron-right"
                    :aria-label="$t('MCP.SETUP.OPEN')"
                    @click.stop="openRole(role)"
                  />
                </div>
              </div>
            </div>

            <div class="mcp-setup__action">
              <VcButton
                icon="lucide-plus"
                :disabled="!!createBlocker"
                :loading="creating"
                @click="createRoles()"
              >
                {{ $t("MCP.SETUP.CREATE") }}
              </VcButton>
              <VcHint v-if="createBlocker">{{ createBlocker }}</VcHint>
            </div>
            <p class="mcp-setup__muted">{{ $t("MCP.SETUP.CREATED_NOTE") }}</p>
          </div>
        </VcCard>

        <VcCard :header="$t('MCP.SETUP.APPLICATIONS')">
          <div class="mcp-setup__card">
            <p
              v-if="!agentSetup.rights.canReadApplications"
              class="mcp-setup__muted"
            >
              {{ $t("MCP.SETUP.APPLICATIONS_NOT_SHOWN") }}
            </p>
            <template v-else>
              <div
                v-for="endpoint in agentSetup.endpoints"
                :key="endpoint.url"
                class="mcp-setup__endpoint"
              >
                <VcField
                  :label="endpoint.title"
                  :model-value="endpoint.url"
                  copyable
                />
                <div
                  v-for="client in endpoint.agentClients"
                  :key="client.presetId"
                  class="mcp-setup__client"
                >
                  <div class="mcp-setup__client-head">
                    <span class="mcp-setup__strong">{{ client.title }}</span>
                    <VcStatus :variant="agentClientVariant(client.state)">{{ $t(agentClientStateKey(client.state)) }}</VcStatus>
                  </div>
                  <div
                    v-if="client.clientIds.length"
                    class="mcp-setup__client-ids"
                  >
                    <VcLabel>{{ $t("MCP.SETUP.CLIENT_IDS") }}</VcLabel>
                    <VcField
                      v-for="clientId in client.clientIds"
                      :key="clientId"
                      :model-value="clientId"
                      copyable
                    />
                  </div>
                  <!-- the application to register, or to add the endpoint to, as the API prepared it -->
                  <div
                    v-if="client.payload"
                    class="mcp-setup__action"
                  >
                    <VcButton
                      size="sm"
                      variant="outline"
                      :icon="client.state === 'not-registered' ? 'lucide-plus' : 'lucide-link'"
                      :disabled="!!applicationBlocker(client) || (saving && savingClient !== clientKey(endpoint, client))"
                      :loading="saving && savingClient === clientKey(endpoint, client)"
                      @click="saveApplication({ endpoint, client })"
                    >
                      {{ client.state === "not-registered" ? $t("MCP.SETUP.REGISTER") : $t("MCP.SETUP.ADD_ENDPOINT") }}
                    </VcButton>
                    <span
                      v-if="client.state === 'other-endpoint'"
                      class="mcp-setup__muted"
                      >{{ $t("MCP.SETUP.ADDS_ENDPOINT_TO", { clientId: client.payload.clientId }) }}</span
                    >
                    <VcHint v-if="applicationBlocker(client)">{{ applicationBlocker(client) }}</VcHint>
                  </div>
                </div>
              </div>
            </template>
          </div>
        </VcCard>

        <VcCard
          v-if="agentSetup.toolsWithoutRole.length"
          :header="$t('MCP.SETUP.TOOLS_WITHOUT_ROLE')"
        >
          <div class="mcp-setup__card">
            <p class="mcp-setup__muted">{{ $t("MCP.SETUP.TOOLS_WITHOUT_ROLE_HINT") }}</p>
            <div
              v-for="scope in agentSetup.toolsWithoutRole"
              :key="scope.scopeName"
              class="mcp-setup__scope"
            >
              <span class="mcp-setup__strong">{{ scope.scopeName }}</span>
              <div class="mcp-setup__chips">
                <code
                  v-for="tool in scope.tools"
                  :key="tool"
                  class="mcp-setup__chip"
                  >{{ tool }}</code
                >
              </div>
            </div>
          </div>
        </VcCard>
      </div>
    </VcContainer>
  </VcBlade>
</template>

<script setup lang="ts">
// Agent setup: the roles the installed modules declare for work through agents, with the platform's roles that cover
// them; the agents' OAuth applications per MCP endpoint; and the tools no declared role opens. Everything shown comes
// from GET api/mcp/setup, and the page only sends the roles and applications it prepared to the platform's own
// endpoints, which check the user's rights in Security.
import { notification, useAsync, useBlade, type IBladeToolbar } from "@vc-shell/framework";
import { VcBlade, VcButton, VcCard, VcContainer, VcField, VcHint, VcInput, VcLabel, VcStatus } from "@vc-shell/framework/ui";
import { computed, onUnmounted, ref } from "vue";
import { useI18n } from "vue-i18n";
import {
  mcpApi,
  platformApi,
  type McpSetupAgentClient,
  type McpSetupEndpoint,
  type McpSetupPlatformRole,
  type McpSetupRole,
  type SecurityResult,
} from "../api";
import { agentSetup } from "../setupState";
import { agentClientStateKey, agentClientVariant, roleStateVariant } from "../utils";

defineBlade({
  url: "/mcp-setup",
  name: "McpSetup",
  isWorkspace: true,
  permissions: ["mcp:manage"],
  menuItem: {
    title: "MCP.MENU.SETUP",
    icon: "lucide-user-cog",
    priority: 5,
  },
});

const { t } = useI18n({ useScope: "global" });
const { activeChildParam, openBlade, exposeToChildren } = useBlade();

// The names typed for the roles to create, and the platform's answer for each role of the last creation
const names = ref<Record<string, string>>({});
const results = ref<Record<string, SecurityResult>>({});

const { loading, action: load } = useAsync(async () => {
  try {
    agentSetup.value = await mcpApi.getSetup();
  } catch (error) {
    notification.error(t("MCP.ALERTS.LOAD_FAILED", { message: (error as Error).message }));
  }
});

// The roles no platform role covers or was made for; every role when the user may not read the platform's roles, and
// the platform refuses the name of one that exists
const isToCreate = (role: McpSetupRole) => !role.state || role.state === "missing";
const rolesToCreate = computed(() => agentSetup.value?.roles.filter(isToCreate) ?? []);

const createBlocker = computed(() => {
  if (!rolesToCreate.value.length) return t("MCP.SETUP.NOTHING_MISSING");
  if (!agentSetup.value?.rights.canCreateRoles) return t("MCP.SETUP.CREATE_NEEDS");
  return undefined;
});

const canRename = (role: McpSetupRole) => !!agentSetup.value?.rights.canCreateRoles && isToCreate(role);
const nameOf = (role: McpSetupRole) => names.value[role.id] ?? role.createPayload.name;

function rename(role: McpSetupRole, value: unknown) {
  names.value[role.id] = String(value ?? "");
}

function failureOf(role: McpSetupRole) {
  const result = results.value[role.id];
  return result && !result.succeeded ? (result.errors ?? []).join(" ") : undefined;
}

// One request per role, as the API prepared it with the name typed for it: the platform creates or refuses each one.
const { loading: creating, action: createRoles } = useAsync(async () => {
  results.value = {};
  for (const role of rolesToCreate.value) {
    const name = names.value[role.id];
    const payload = name === undefined ? role.createPayload : { ...role.createPayload, name: name.trim() };
    try {
      results.value[role.id] = await platformApi.saveRole(payload);
    } catch (error) {
      results.value[role.id] = { succeeded: false, errors: [(error as Error).message] };
    }
  }
  await load();
});

// A platform role that covers the declared role, or one made for it that lacks some of its permissions
function platformRoleState(platformRole: McpSetupPlatformRole) {
  return platformRole.covers
    ? t("MCP.SETUP.COVERED", { role: platformRole.name })
    : t("MCP.SETUP.INCOMPLETE", { role: platformRole.name, count: platformRole.missingPermissions.length });
}

function openRole(role: McpSetupRole) {
  openBlade({ name: "McpSetupRole", param: role.id });
}

const clientKey = (endpoint: McpSetupEndpoint, client: McpSetupAgentClient) => `${endpoint.url}|${client.presetId}`;
const savingClient = ref<string>();

// Why the user may not save the application prepared for an agent kind, if they may not: a new one needs the create and
// update rights, an endpoint added to a stored one the update right
function applicationBlocker(client: McpSetupAgentClient) {
  const rights = agentSetup.value?.rights;
  if (client.state === "not-registered") return rights?.canRegisterApplications ? undefined : t("MCP.SETUP.REGISTER_NEEDS");
  return rights?.canUpdateApplications ? undefined : t("MCP.SETUP.ADD_ENDPOINT_NEEDS");
}

// Register: a new application of the agent kind for the endpoint. Add the endpoint: the stored application of the kind
// with the endpoint added. The response is the saved application, with the client id to hand out.
const { loading: saving, action: saveApplication } = useAsync(
  async (args?: { endpoint: McpSetupEndpoint; client: McpSetupAgentClient }) => {
    const { endpoint, client } = args!;
    savingClient.value = clientKey(endpoint, client);
    try {
      const saved = await platformApi.saveApplication(client.payload!);
      notification.success(
        client.state === "not-registered"
          ? t("MCP.SETUP.REGISTERED", { agent: client.title, clientId: saved.clientId })
          : t("MCP.SETUP.ENDPOINT_ADDED", { agent: client.title }),
      );
    } catch (error) {
      notification.error((error as Error).message);
    }
    await load();
  },
);

load();

// the answer lives as long as the page, so a later visit never shows this one
onUnmounted(() => (agentSetup.value = undefined));

const bladeToolbar = ref<IBladeToolbar[]>([
  { id: "refresh", title: t("MCP.TOOLBAR.REFRESH"), icon: "lucide-refresh-cw", clickHandler: () => load() },
]);

exposeToChildren({ reload: () => load() });
</script>

<style lang="scss">
.mcp-setup {
  padding: 20px 22px 36px;
  display: flex;
  flex-direction: column;
  gap: 16px;

  &__card {
    display: flex;
    flex-direction: column;
    gap: 16px;
    padding: 16px;
  }

  &__roles {
    display: flex;
    flex-direction: column;
    border: 1px solid var(--neutrals-200);
    border-radius: 6px;
    overflow: hidden;
  }

  &__role {
    display: grid;
    grid-template-columns: minmax(140px, 1.4fr) minmax(0, 1.2fr) 88px 56px minmax(0, 1.6fr) minmax(0, 1.2fr) 24px;
    align-items: center;
    gap: 12px;
    padding: 10px 12px;
    border-top: 1px solid var(--neutrals-200);
    font-size: 13px;
    word-break: break-word;

    &:first-child {
      border-top: none;
    }

    &--head {
      background: var(--neutrals-50);
      color: var(--neutrals-500);
      font-size: 12px;
      font-weight: 600;
      text-transform: uppercase;
    }

    &--item {
      cursor: pointer;

      &:hover {
        background: var(--neutrals-50);
      }
    }

    &--active,
    &--active:hover {
      background: var(--primary-50, var(--neutrals-100));
    }
  }

  &__name,
  &__lines,
  &__client-ids,
  &__scope {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
  }

  &__state {
    display: flex;
    align-items: flex-start;
    gap: 8px;
  }

  &__dot {
    flex-shrink: 0;
    margin-top: 4px;
  }

  &__strong {
    font-weight: 600;
  }

  &__created {
    color: var(--success-600, var(--success-500));
    font-size: 12px;
  }

  &__muted {
    margin: 0;
    color: var(--neutrals-500);
    font-size: 13px;
  }

  &__action {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px 12px;
  }

  &__endpoint {
    display: flex;
    flex-direction: column;
    gap: 12px;
    padding: 12px 14px;
    border: 1px solid var(--neutrals-200);
    border-radius: 8px;
  }

  &__client {
    display: flex;
    flex-direction: column;
    gap: 8px;
    padding-top: 12px;
    border-top: 1px solid var(--neutrals-200);
  }

  &__client-head {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }

  &__scope {
    gap: 6px;
  }

  &__chips {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }

  &__chip {
    padding: 2px 8px;
    border-radius: 10px;
    background: var(--neutrals-100);
    font-size: 12px;
  }

  @media (max-width: 767px) {
    padding: 12px;

    &__role {
      grid-template-columns: 1fr;
      gap: 6px;

      &--head {
        display: none;
      }
    }

    &__cell[data-label]::before {
      content: attr(data-label) ": ";
      color: var(--neutrals-500);
    }

    &__open {
      display: none;
    }
  }
}
</style>
