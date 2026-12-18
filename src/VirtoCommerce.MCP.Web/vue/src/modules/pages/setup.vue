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
        <!-- whether agents can work: part of the page's answer, so every change made below updates it -->
        <!-- each section folds by its header, as cards do on other Admin Shell pages: Readiness starts open, the others folded -->
        <VcCard
          :header="$t('MCP.SETUP.READINESS.TITLE')"
          is-collapsable
        >
          <!-- the verdict, in the header so that it shows also when the card is folded: a critical finding stops agents
               from working, the others are left to look at -->
          <template #actions>
            <div class="mcp-setup__verdict">
              <VcStatus
                :variant="agentSetup.readiness.ready ? 'success' : 'danger'"
                extend
              >
                {{ verdict }}
              </VcStatus>
              <span
                v-if="toLookAt"
                class="mcp-setup__muted"
              >
                {{ toLookAt }}
              </span>
            </div>
          </template>
          <div class="mcp-setup__card">
            <div
              v-if="agentSetup.readiness.endpoints.length"
              class="mcp-setup__group"
            >
              <VcLabel>{{ $t("MCP.SETUP.READINESS.ENDPOINTS") }}</VcLabel>
              <div class="mcp-setup__endpoints">
                <div
                  v-for="endpoint in agentSetup.readiness.endpoints"
                  :key="endpoint.url"
                  class="mcp-setup__endpoint"
                >
                  <div class="mcp-setup__lines mcp-setup__address">
                    <span
                      v-if="endpoint.title"
                      class="mcp-setup__strong"
                      >{{ endpoint.title }}</span
                    >
                    <VcField
                      :model-value="endpoint.url"
                      copyable
                    />
                  </div>
                  <!-- the platform issues tokens only for the endpoints Authorization:Resources lists; a critical finding gives the line -->
                  <VcStatus :variant="endpoint.isTokenResource ? 'success' : 'danger'">
                    {{
                      endpoint.isTokenResource
                        ? $t("MCP.SETUP.READINESS.IN_RESOURCES")
                        : $t("MCP.SETUP.READINESS.NOT_IN_RESOURCES")
                    }}
                  </VcStatus>
                </div>
              </div>
            </div>

            <div class="mcp-setup__group">
              <VcLabel>{{ $t("MCP.SETUP.READINESS.FINDINGS") }}</VcLabel>
              <!-- in the API's order, critical first, in the server's words. A finding's id names its kind, which several
                   findings can share. -->
              <div
                v-if="agentSetup.readiness.findings.length"
                class="mcp-setup__findings"
              >
                <div
                  v-for="(finding, index) in agentSetup.readiness.findings"
                  :key="index"
                  class="mcp-setup__finding"
                >
                  <div class="mcp-setup__finding-head">
                    <VcStatus :variant="SEVERITY_VARIANTS[finding.severity]">
                      {{ $t(severityKey(finding.severity)) }}
                    </VcStatus>
                    <span class="mcp-setup__strong mcp-setup__finding-title">{{ finding.title }}</span>
                  </div>
                  <p
                    v-if="finding.why"
                    class="mcp-setup__muted"
                  >
                    {{ finding.why }}
                  </p>
                  <p v-if="finding.evidence">{{ finding.evidence }}</p>
                  <p v-if="finding.fix">
                    <span class="mcp-setup__strong">{{ $t("MCP.SETUP.READINESS.FIX") }}</span> {{ finding.fix }}
                  </p>
                  <p v-if="finding.screen">
                    <span class="mcp-setup__strong">{{ $t("MCP.SETUP.READINESS.WHERE") }}</span> {{ finding.screen }}
                  </p>
                </div>
              </div>
              <p
                v-else
                class="mcp-setup__muted"
              >
                {{ $t("MCP.SETUP.READINESS.NOTHING_MISSING") }}
              </p>
            </div>

            <!-- the checks whose data the user may not read in Security, each with the permission it needs -->
            <ul
              v-if="agentSetup.readiness.notChecked.length"
              class="mcp-setup__not-checked"
            >
              <li
                v-for="notChecked in agentSetup.readiness.notChecked"
                :key="notChecked.check"
              >
                <i18n-t
                  keypath="MCP.SETUP.READINESS.NOT_CHECKED"
                  tag="span"
                  scope="global"
                >
                  <template #check>{{ notChecked.title }}</template>
                  <template #permission>
                    <code>{{ notChecked.permission }}</code>
                  </template>
                </i18n-t>
              </li>
            </ul>
          </div>
        </VcCard>

        <VcCard
          :header="$t('MCP.SETUP.ROLES')"
          is-collapsable
          is-collapsed
        >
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
              <!-- in the API's order, which puts the roles to create last -->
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
                  <span class="mcp-setup__strong">{{ role.name }}</span>
                  <span
                    v-if="results[role.id]?.succeeded"
                    class="mcp-setup__created"
                    >{{ $t("MCP.SETUP.CREATED") }}</span
                  >
                  <!-- the platform's refusal, such as a name another role has: that role is renamed in Security → Roles -->
                  <VcHint
                    v-else-if="failureOf(role)"
                    error
                    >{{ failureOf(role) }}</VcHint
                  >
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

        <VcCard
          :header="$t('MCP.SETUP.APPLICATIONS')"
          is-collapsable
          is-collapsed
        >
          <div class="mcp-setup__card">
            <p
              v-if="!agentSetup.rights.canReadApplications"
              class="mcp-setup__muted"
            >
              {{ $t("MCP.SETUP.APPLICATIONS_NOT_SHOWN") }}
            </p>
            <template v-else>
              <!-- a row per MCP endpoint and kind of agent, in the API's order, which keeps the rows of an agent together: a
                   table on desktop, a card per row on a phone -->
              <div
                class="mcp-setup__clients"
                role="table"
              >
                <div
                  class="mcp-setup__client mcp-setup__client--head"
                  role="row"
                >
                  <span role="columnheader">{{ $t("MCP.SETUP.AGENT") }}</span>
                  <span role="columnheader">{{ $t("MCP.SETUP.ENDPOINT") }}</span>
                  <span role="columnheader">{{ $t("MCP.SETUP.STATE") }}</span>
                  <span role="columnheader">{{ $t("MCP.SETUP.CLIENT_IDS") }}</span>
                </div>
                <div
                  v-for="client in agentSetup.agentClients"
                  :key="clientKey(client)"
                  class="mcp-setup__client"
                  role="row"
                >
                  <div
                    class="mcp-setup__agent"
                    role="cell"
                  >
                    <span class="mcp-setup__strong">{{ client.title }}</span>
                    <VcButton
                      variant="ghost"
                      size="icon-sm"
                      icon="lucide-info"
                      :aria-label="$t('MCP.SETUP.HOW_TO_CONNECT', { agent: client.title })"
                      aria-haspopup="dialog"
                      :aria-expanded="guideShown && guideRow === client"
                      @click="toggleGuide(client, $event)"
                    />
                  </div>
                  <div
                    class="mcp-setup__cell mcp-setup__lines"
                    role="cell"
                    :data-label="$t('MCP.SETUP.ENDPOINT')"
                  >
                    <span v-if="client.endpoint.title">{{ client.endpoint.title }}</span>
                    <VcField
                      :model-value="client.endpoint.url"
                      copyable
                    />
                  </div>
                  <div
                    class="mcp-setup__cell mcp-setup__stack"
                    role="cell"
                    :data-label="$t('MCP.SETUP.STATE')"
                  >
                    <VcStatus :variant="agentClientVariant(client.state)">{{ $t(agentClientStateKey(client.state)) }}</VcStatus>
                    <!-- the application to register, or to add the endpoint to, as the API prepared it -->
                    <template v-if="client.payload">
                      <VcButton
                        size="sm"
                        variant="outline"
                        :icon="client.state === 'not-registered' ? 'lucide-plus' : 'lucide-link'"
                        :disabled="!!applicationBlocker(client) || isWaiting(clientKey(client))"
                        :loading="isRunning(clientKey(client))"
                        @click="saveApplication(client)"
                      >
                        {{ client.state === "not-registered" ? $t("MCP.SETUP.REGISTER") : $t("MCP.SETUP.ADD_ENDPOINT") }}
                      </VcButton>
                      <span
                        v-if="client.state === 'other-endpoint'"
                        class="mcp-setup__muted"
                        >{{ $t("MCP.SETUP.ADDS_ENDPOINT_TO", { clientId: client.payload.clientId }) }}</span
                      >
                      <VcHint v-if="applicationBlocker(client)">{{ applicationBlocker(client) }}</VcHint>
                    </template>
                    <!-- an application that lists the endpoint; deleting it cuts off every endpoint it serves. With several, each
                         button names its client id. -->
                    <template v-if="client.state === 'registered'">
                      <VcButton
                        v-for="application in client.applications"
                        :key="application.clientId"
                        size="sm"
                        variant="outline"
                        icon="lucide-trash-2"
                        :aria-label="$t('MCP.SETUP.DELETE_APPLICATION', { clientId: application.clientId })"
                        :disabled="!agentSetup.rights.canDeleteApplications || isWaiting(deleteKey(client, application))"
                        :loading="isRunning(deleteKey(client, application))"
                        @click="deleteApplication(client, application)"
                      >
                        {{
                          client.applications.length > 1
                            ? $t("MCP.SETUP.DELETE_APPLICATION", { clientId: application.clientId })
                            : $t("MCP.SETUP.DELETE")
                        }}
                      </VcButton>
                      <VcHint v-if="!agentSetup.rights.canDeleteApplications">{{ $t("MCP.SETUP.DELETE_APPLICATION_NEEDS") }}</VcHint>
                    </template>
                  </div>
                  <div
                    class="mcp-setup__cell mcp-setup__applications"
                    role="cell"
                    :data-label="$t('MCP.SETUP.CLIENT_IDS')"
                  >
                    <div
                      v-for="application in client.applications"
                      :key="application.clientId"
                      class="mcp-setup__lines"
                    >
                      <VcField
                        :model-value="application.clientId"
                        copyable
                      />
                      <!-- the addresses it serves, which say which endpoints "Registered for other endpoints" means -->
                      <span
                        v-if="application.resources.length"
                        class="mcp-setup__serves"
                        >{{ $t("MCP.SETUP.SERVES", { resources: application.resources.join(", ") }) }}</span
                      >
                    </div>
                    <span v-if="!client.applications.length">—</span>
                  </div>
                </div>
              </div>

              <!-- How to connect: one popover, at the button of the row it is open for -->
              <VcPopover
                ref="guidePopover"
                v-model:show="guideShown"
                :anchor-ref="guideAnchor"
                :title="guide?.title"
                role="dialog"
                :aria-label="guide?.title"
                width="320px"
                max-width="400px"
                :max-height="480"
              >
                <div
                  v-if="guide"
                  class="mcp-setup__guide"
                >
                  <ol class="mcp-setup__steps">
                    <li
                      v-for="(step, index) in guide.steps"
                      :key="index"
                    >
                      <!-- the endpoint, the client id and the names to type are code, never translated -->
                      <i18n-t
                        v-if="step.key"
                        :keypath="step.key"
                        tag="span"
                        scope="global"
                      >
                        <template #url>
                          <code>{{ guide.url }}</code>
                          <VcButton
                            class="mcp-setup__copy"
                            size="icon-sm"
                            icon-size="s"
                            text
                            :icon="copyIcon('url')"
                            :aria-label="$t('COMPONENTS.CONTROLS.COPY_TO_CLIPBOARD')"
                            @click="copy('url', guide.url)"
                          />
                        </template>
                        <template #clientId>
                          <code>{{ guide.clientId ?? CLIENT_ID_PLACEHOLDER }}</code>
                          <VcButton
                            v-if="guide.clientId"
                            class="mcp-setup__copy"
                            size="icon-sm"
                            icon-size="s"
                            text
                            :icon="copyIcon('clientId')"
                            :aria-label="$t('COMPONENTS.CONTROLS.COPY_TO_CLIPBOARD')"
                            @click="copy('clientId', guide.clientId)"
                          />
                        </template>
                        <template #redirectUris>
                          <template
                            v-for="(uri, index) in guide.redirectUris"
                            :key="uri"
                          >
                            <template v-if="index">, </template>
                            <code>{{ uri }}</code>
                          </template>
                        </template>
                        <template #command>
                          <code>{{ MCP_COMMAND }}</code>
                        </template>
                        <template #server>
                          <code>{{ guide.serverName }}</code>
                        </template>
                        <template #name>
                          <code>{{ CONNECTOR_NAME }}</code>
                        </template>
                        <template #file>
                          <code>{{ VSCODE_FILE }}</code>
                        </template>
                      </i18n-t>
                      <span v-else>{{ step.text }}</span>
                      <div
                        v-if="step.code"
                        class="mcp-setup__snippet"
                      >
                        <pre><code>{{ step.code }}</code></pre>
                        <VcButton
                          size="icon-sm"
                          icon-size="s"
                          text
                          :icon="copyIcon(`step-${index}`)"
                          :aria-label="$t('COMPONENTS.CONTROLS.COPY_TO_CLIPBOARD')"
                          @click="copy(`step-${index}`, step.code)"
                        />
                      </div>
                    </li>
                  </ol>
                  <a
                    class="mcp-setup__guide-link"
                    :href="GUIDE_URL"
                    target="_blank"
                    rel="noopener"
                  >
                    {{ $t("MCP.SETUP.FULL_GUIDE") }}
                    <VcIcon
                      icon="lucide-external-link"
                      size="xs"
                    />
                  </a>
                </div>
              </VcPopover>
            </template>
          </div>
        </VcCard>

        <VcCard
          v-if="agentSetup.toolsWithoutRole.length"
          :header="$t('MCP.SETUP.TOOLS_WITHOUT_ROLE')"
          is-collapsable
          is-collapsed
        >
          <div class="mcp-setup__card">
            <p class="mcp-setup__muted">{{ $t("MCP.SETUP.TOOLS_WITHOUT_ROLE_HINT") }}</p>
            <div
              v-for="scope in agentSetup.toolsWithoutRole"
              :key="scope.scopeName"
              class="mcp-setup__scope"
            >
              <span class="mcp-setup__strong">{{ scope.scopeName }}</span>
              <div class="mcp-setup__ids">
                <code
                  v-for="tool in scope.tools"
                  :key="tool"
                  class="mcp-setup__id"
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
// Agent setup: whether the platform is ready for agents, with the endpoints to hand out and what is still missing; the
// roles the installed modules declare for work through agents, with the platform's roles that cover them; the agents'
// OAuth applications per MCP endpoint, with how to connect each agent; and the tools no declared role opens. Everything
// shown comes from GET api/mcp/setup, and the page only sends the roles and applications it prepared, and the deletes
// of applications, to the platform's own endpoints, which check the user's rights in Security.
import { notification, useAsync, useBlade, usePopup, type IBladeToolbar } from "@vc-shell/framework";
import {
  VcBlade,
  VcButton,
  VcCard,
  VcContainer,
  VcField,
  VcHint,
  VcIcon,
  VcLabel,
  VcPopover,
  VcStatus,
} from "@vc-shell/framework/ui";
import { computed, onUnmounted, ref, watch } from "vue";
import { useI18n } from "vue-i18n";
import {
  mcpApi,
  platformApi,
  type McpFinding,
  type McpSetupAgentApplication,
  type McpSetupAgentClient,
  type McpSetupPlatformRole,
  type McpSetupRole,
  type SecurityResult,
} from "../api";
import { useChanges } from "../changes";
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

const { t, te } = useI18n({ useScope: "global" });
const { activeChildParam, openBlade, exposeToChildren } = useBlade();
const { showConfirmation } = usePopup();

// The platform's answer for each role of the last creation
const results = ref<Record<string, SecurityResult>>({});

const { loading, action: load } = useAsync(async () => {
  try {
    agentSetup.value = await mcpApi.getSetup();
  } catch (error) {
    notification.error(t("MCP.ALERTS.LOAD_FAILED", { message: (error as Error).message }));
  }
});

// A load after anything but a creation: the answers of the last creation are out of date then, and go
function reload() {
  results.value = {};
  return load();
}

// The readiness check's verdict: a critical finding stops agents from working, and the other findings are left to look
// at. The locales have no plural forms, so one finding has a text of its own.
const countText = (count: number, one: string, many: string) => (count === 1 ? t(one) : t(many, { count }));

const verdict = computed(() => {
  const readiness = agentSetup.value?.readiness;
  if (readiness?.ready) return t("MCP.SETUP.READINESS.READY");
  const critical = readiness?.findings.filter((x) => x.severity === "critical").length ?? 0;
  return countText(critical, "MCP.SETUP.READINESS.TO_FIX_ONE", "MCP.SETUP.READINESS.TO_FIX");
});

const toLookAt = computed(() => {
  const readiness = agentSetup.value?.readiness;
  const others = readiness?.ready ? readiness.findings.filter((x) => x.severity !== "critical").length : 0;
  return others ? countText(others, "MCP.SETUP.READINESS.TO_LOOK_AT_ONE", "MCP.SETUP.READINESS.TO_LOOK_AT") : undefined;
});

// A finding's severity (McpFindingSeverities) as a status, and its name
const SEVERITY_VARIANTS = { critical: "danger", warning: "warning", info: "info" } as const;
const severityKey = (severity: McpFinding["severity"]) => `MCP.SETUP.READINESS.SEVERITIES.${severity.toUpperCase()}`;

// The roles the API prepared a creation for: no platform role covers them or was made for them, or the user may not read
// the platform's roles, and the platform refuses the name of one that exists
const rolesToCreate = computed(() => agentSetup.value?.roles.filter((x) => x.createPayload) ?? []);

const createBlocker = computed(() => {
  if (!rolesToCreate.value.length) return t("MCP.SETUP.NOTHING_MISSING");
  if (!agentSetup.value?.rights.canCreateRoles) return t("MCP.SETUP.CREATE_NEEDS");
  return undefined;
});

function failureOf(role: McpSetupRole) {
  const result = results.value[role.id];
  return result && !result.succeeded ? (result.errors ?? []).join(" ") : undefined;
}

// One request per role, as the API prepared it: the platform creates or refuses each one. A role refused for a name
// another role has is created by the next press, once that role is renamed in Security → Roles.
const { loading: creating, action: createRoles } = useAsync(async () => {
  results.value = {};
  for (const role of rolesToCreate.value) {
    try {
      results.value[role.id] = await platformApi.saveRole(role.createPayload!);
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

// A row of the applications is a kind of agent at an MCP endpoint
const clientKey = (client: McpSetupAgentClient) => `${client.endpoint.url}|${client.presetId}`;
const deleteKey = (client: McpSetupAgentClient, application: McpSetupAgentApplication) =>
  `${clientKey(client)}|${application.clientId}`;
const applicationName = (application: McpSetupAgentApplication) => application.displayName || application.clientId;

// Why the user may not save the application prepared for an agent kind, if they may not: a new one needs the create and
// update rights, an endpoint added to a stored one the update right
function applicationBlocker(client: McpSetupAgentClient) {
  const rights = agentSetup.value?.rights;
  if (client.state === "not-registered") return rights?.canRegisterApplications ? undefined : t("MCP.SETUP.REGISTER_NEEDS");
  return rights?.canUpdateApplications ? undefined : t("MCP.SETUP.ADD_ENDPOINT_NEEDS");
}

// The save or delete of an application: one runs at a time, its button shows the progress and the others wait
const { run, isRunning, isWaiting } = useChanges(reload);

// Register: a new application of the agent kind for the endpoint. Add the endpoint: the stored application of the kind
// with the endpoint added. The response is the saved application, with the client id to hand out. The platform replaces
// the whole application with what it gets, so the payload is read again just before: a change made in Security since
// the page loaded stays, and an agent kind registered meanwhile is not registered twice.
function saveApplication(client: McpSetupAgentClient) {
  return run(clientKey(client), async () => {
    const current = (await mcpApi.getSetup()).agentClients.find(
      (x) => x.presetId === client.presetId && x.endpoint.url === client.endpoint.url,
    );
    // done meanwhile: the reload shows it
    if (!current?.payload || current.state !== client.state) return;

    const saved = await platformApi.saveApplication(current.payload);
    notification.success(
      client.state === "not-registered"
        ? t("MCP.SETUP.REGISTERED", { agent: client.title, clientId: saved.clientId })
        : t("MCP.SETUP.ENDPOINT_ADDED", { agent: client.title }),
    );
  });
}

// Deleting an application disconnects every agent signed in with it at once, at every endpoint it serves, not only at
// the row's: the user confirms it with all of them.
async function deleteApplication(client: McpSetupAgentClient, application: McpSetupAgentApplication) {
  const question = t("MCP.SETUP.CONFIRM_DELETE_APPLICATION", {
    application: applicationName(application),
    clientId: application.clientId,
    resources: application.resources.join(", "),
  });
  if (!(await showConfirmation(question))) return;

  await run(deleteKey(client, application), async () => {
    await platformApi.deleteApplication(application.clientId);
    notification.success(t("MCP.SETUP.APPLICATION_DELETED", { application: applicationName(application) }), { timeout: 2500 });
  });
}

// How to connect the agent of a row (README, "Connect an AI agent"): its steps, with the row's endpoint and the client id
// to enter, in a popover at the row's button. The commands, the file and the addresses are built here and shown as code:
// they are never translated.
const GUIDE_URL = "https://github.com/VirtoCommerce/vc-module-mcp#connect-an-ai-agent";
const CONNECTOR_NAME = "Virto Commerce";
const MCP_COMMAND = "/mcp";
const VSCODE_FILE = ".vscode/mcp.json";
// the client id the steps show until the agent kind has an application for the endpoint
const CLIENT_ID_PLACEHOLDER = "<client id>";

interface GuideStep {
  /** A translation key, such as MCP.SETUP.GUIDE.*: its text shows the endpoint, the client id and the names to type as code */
  key?: string;
  /** Or plain text, from a kind of agent a module or a solution adds: the endpoint and the client id are filled in */
  text?: string;
  /** A command or a file to copy, under the text */
  code?: string;
}

const guideRow = ref<McpSetupAgentClient>();
const guideAnchor = ref<HTMLElement>();
const guideShown = ref(false);
const guidePopover = ref<{ panelEl: HTMLElement | null }>();

function toggleGuide(client: McpSetupAgentClient, event: Event) {
  if (guideShown.value && guideRow.value === client) {
    guideShown.value = false;
    return;
  }
  guideRow.value = client;
  guideAnchor.value = event.currentTarget as HTMLElement;
  guideShown.value = true;
}

// The kind's steps (McpAgentClientPreset.ConnectSteps) after what the row still needs, or the generic step for a kind that
// brings none. A step's text is a translation key or, from a kind a module or a solution adds, plain text.
function guideSteps(client: McpSetupAgentClient, clientId = CLIENT_ID_PLACEHOLDER): GuideStep[] {
  const url = client.endpoint.url;
  const first: GuideStep[] = [];
  if (client.state === "other-endpoint") first.push({ key: "MCP.SETUP.GUIDE.ADD_ENDPOINT_FIRST" });
  if (client.state === "not-registered") first.push({ key: "MCP.SETUP.GUIDE.REGISTER_FIRST" });
  if (!client.connectSteps.length) return [...first, { key: "MCP.SETUP.GUIDE.OTHER" }];

  const textValues = { url, clientId, redirectUris: client.redirectUris.join(", ") };
  // the endpoint's own server name, so that an agent connected to several endpoints keeps them apart
  const codeValues = { url, clientId, callbackPort: callbackPort(client), server: client.endpoint.serverName };
  return [
    ...first,
    ...client.connectSteps.map((step) => ({
      ...(te(step.text) ? { key: step.text } : { text: fillIn(step.text, textValues) }),
      code: step.code ? fillIn(step.code, codeValues) : undefined,
    })),
  ];
}

// The port an agent such as Claude Code listens on for the end of the sign-in: of its first redirect URI
function callbackPort(client: McpSetupAgentClient) {
  const uri = client.redirectUris[0];
  return uri ? new URL(uri).port : "";
}

// Fills in the {names} a step names; a name it does not know stays as it is
function fillIn(template: string, values: Record<string, string>) {
  return template.replace(/\r\n/g, "\n").replace(/\{(\w+)\}/g, (match, name: string) => values[name] ?? match);
}

const guide = computed(() => {
  const client = guideRow.value;
  if (!client) return undefined;
  // none before the agent kind is registered
  const clientId = client.clientId ?? undefined;
  return {
    title: t("MCP.SETUP.HOW_TO_CONNECT", { agent: client.title }),
    url: client.endpoint.url,
    serverName: client.endpoint.serverName,
    clientId,
    redirectUris: client.redirectUris,
    steps: guideSteps(client, clientId),
  };
});

// The popover sits at the end of the page: a keyboard user lands in it when it opens, and back on the row's button when it
// closes
watch(
  () => guidePopover.value?.panelEl,
  (panel) => panel?.querySelector<HTMLElement>("a[href], button:not([disabled])")?.focus(),
  { flush: "post" },
);
watch(guideShown, (shown) => {
  const focused = document.activeElement;
  if (!shown && (focused === document.body || guidePopover.value?.panelEl?.contains(focused))) guideAnchor.value?.focus();
});

// The copy button that has just copied shows a check for a second, as the one of a field does
const copied = ref<string>();
const copyIcon = (key: string) => (copied.value === key ? "lucide-check" : "lucide-copy");

async function copy(key: string, text: string) {
  await navigator.clipboard?.writeText(text);
  copied.value = key;
  setTimeout(() => {
    if (copied.value === key) copied.value = undefined;
  }, 1000);
}

load();

// the answer lives as long as the page, so a later visit never shows this one
onUnmounted(() => (agentSetup.value = undefined));

const bladeToolbar = ref<IBladeToolbar[]>([
  { id: "refresh", title: t("MCP.TOOLBAR.REFRESH"), icon: "lucide-refresh-cw", clickHandler: () => reload() },
]);

exposeToChildren({ reload: () => reload() });
</script>

<style lang="scss">
.mcp-setup {
  padding: 20px 22px 36px;
  display: flex;
  flex-direction: column;
  gap: 16px;
  // the text size of the shell's fields and tables; text left unsized would take the shell's larger root size
  font-size: 0.875rem;
  line-height: 1.125rem;
  // the tables answer to the page's own width, which a blade opened beside it takes half of
  container: mcp-setup / inline-size;

  &__card {
    display: flex;
    flex-direction: column;
    gap: 16px;
    padding: 16px;
  }

  &__roles,
  &__clients,
  &__endpoints,
  &__findings {
    display: flex;
    flex-direction: column;
    border: 1px solid var(--neutrals-200);
    border-radius: 6px;
    overflow: hidden;
  }

  &__role,
  &__client {
    display: grid;
    align-items: center;
    gap: 12px;
    padding: 10px 12px;
    border-top: 1px solid var(--neutrals-200);
    word-break: break-word;

    &:first-child {
      border-top: none;
    }

    // as the shell's table headers
    &--head {
      background: var(--neutrals-50);
      font-weight: 600;
    }
  }

  &__role {
    grid-template-columns: minmax(140px, 1.4fr) minmax(0, 1.2fr) 88px 56px minmax(0, 1.6fr) minmax(0, 1.2fr) 24px;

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

  // the cells of an application hold several lines, from the top
  &__client {
    grid-template-columns: minmax(120px, 1fr) minmax(0, 1.5fr) minmax(0, 1.3fr) minmax(0, 1.6fr);
    align-items: start;

    &--head {
      align-items: center;
    }
  }

  &__name,
  &__lines,
  &__scope {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
  }

  // a status with the button that changes it, each as wide as its content
  &__stack {
    display: flex;
    flex-direction: column;
    align-items: flex-start;
    gap: 6px;
    min-width: 0;
  }

  &__applications {
    display: flex;
    flex-direction: column;
    gap: 8px;
    min-width: 0;
  }

  &__agent,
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
    font-size: 13px;
  }

  // as a setting's description in Settings
  &__muted {
    margin: 0;
    color: var(--neutrals-500);
    font-size: 13px;
    line-height: 1.45;
  }

  // as a setting's description in Settings
  &__serves {
    color: var(--neutrals-500);
    font-size: 13px;
  }

  &__action {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px 12px;
  }

  &__scope {
    gap: 6px;
  }

  &__ids {
    display: flex;
    flex-wrap: wrap;
    gap: 4px 16px;
  }

  // as a setting's key in Settings, in the shell's code font
  &__id {
    color: var(--neutrals-400);
    font-size: 11px;
    word-break: break-all;
  }

  // Readiness: the verdict and what is left to look at, each as wide as its content
  // in the card's header, beside its title
  &__verdict {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: flex-end;
    gap: 4px 10px;
  }

  // a list under its label
  &__group {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }

  // the rows of the endpoints and of the findings, as the rows of the tables
  &__endpoint,
  &__finding {
    padding: 10px 12px;
    border-top: 1px solid var(--neutrals-200);
    word-break: break-word;

    &:first-child {
      border-top: none;
    }
  }

  // whether the platform issues tokens for the endpoint: at its side, or under it on a narrow blade
  &__endpoint {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-start;
    justify-content: space-between;
    gap: 6px 12px;
  }

  &__address {
    flex: 1 1 240px;
  }

  &__finding {
    display: flex;
    flex-direction: column;
    gap: 4px;

    p {
      margin: 0;
    }
  }

  // the title at the side of the severity, or under it on a narrow blade
  &__finding-head {
    display: flex;
    flex-wrap: wrap;
    align-items: baseline;
    gap: 4px 8px;
  }

  &__finding-title {
    flex: 1 1 240px;
    min-width: 0;
  }

  &__not-checked {
    margin: 0;
    padding-inline-start: 18px;
    list-style: disc;
    color: var(--neutrals-500);
    font-size: 13px;
    line-height: 1.45;

    li + li {
      margin-top: 4px;
    }

    // as a setting's key in Settings, in the shell's code font
    code {
      color: var(--neutrals-400);
      font-size: 11px;
      word-break: break-all;
    }
  }

  // How to connect: the popover is moved out of the page, so these classes stand on their own
  &__guide {
    display: flex;
    flex-direction: column;
    gap: 12px;
    padding: 12px 16px 16px;
    font-size: 0.875rem;
    line-height: 20px;

    // what the user copies into a config keeps the monospace font
    code {
      padding: 1px 4px;
      border-radius: 4px;
      background: var(--neutrals-100);
      font-size: var(--hint-font-size);
      word-break: break-all;
    }
  }

  &__steps {
    margin: 0;
    padding-inline-start: 20px;
    list-style: decimal;

    li + li {
      margin-top: 8px;
    }
  }

  &__copy {
    vertical-align: middle;
  }

  &__snippet {
    display: flex;
    align-items: flex-start;
    gap: 4px;
    margin-top: 6px;

    pre {
      flex: 1 1 auto;
      min-width: 0;
      margin: 0;
      padding: 8px 10px;
      border-radius: 6px;
      background: var(--neutrals-100);
      font-size: var(--hint-font-size);
      line-height: 18px;
      white-space: pre-wrap;
      word-break: break-all;
    }

    code {
      padding: 0;
      background: none;
    }
  }

  &__guide-link {
    display: inline-flex;
    align-self: flex-start;
    align-items: center;
    gap: 4px;
    color: var(--link-text-color);
    text-decoration: none;

    &:hover {
      color: var(--link-text-color-hover);
      text-decoration: underline;
    }
  }

  // A narrow page, on a phone or beside a role's blade, shows each role and each application as a card with its fields
  // labelled: in the table, the columns would shrink to a few letters a line
  @container mcp-setup (max-width: 880px) {
    &__role,
    &__client {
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

  @media (max-width: 767px) {
    padding: 12px;
  }
}
</style>
