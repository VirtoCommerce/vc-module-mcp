<template>
  <VcBlade
    :title="role?.name ?? $t('MCP.SETUP.ROLE')"
    width="50%"
  >
    <VcContainer>
      <div
        v-if="role && agentSetup"
        class="mcp-setup-role"
      >
        <VcCard :header="$t('MCP.SETUP.ROLE')">
          <div class="mcp-setup-role__card">
            <p
              v-if="role.description"
              class="mcp-setup-role__description"
            >
              {{ role.description }}
            </p>
            <VcRow class="mcp-setup-role__row">
              <VcCol>
                <VcField
                  :label="$t('MCP.SETUP.MODULE')"
                  :model-value="role.moduleId"
                />
              </VcCol>
              <VcCol>
                <VcField
                  :label="$t('MCP.FIELDS.SCOPE')"
                  :model-value="role.scopeName"
                />
              </VcCol>
            </VcRow>
            <!-- who approves the role's changes; an approver role is the one that approves -->
            <VcBanner
              v-if="!role.isApprover"
              variant="info"
              icon="lucide-info"
            >
              {{ $t("MCP.SETUP.APPROVER_NOTE") }}
            </VcBanner>
          </div>
        </VcCard>

        <VcCard :header="$t('MCP.SETUP.PLATFORM_ROLES')">
          <div class="mcp-setup-role__card">
            <p
              v-if="!role.state"
              class="mcp-setup-role__description"
            >
              {{ $t("MCP.SETUP.NOT_SHOWN") }}
            </p>
            <p
              v-else-if="role.state === 'missing'"
              class="mcp-setup-role__description"
            >
              {{ $t("MCP.SETUP.NO_PLATFORM_ROLE") }}
            </p>
            <div
              v-for="platformRole in role.platformRoles"
              :key="platformRole.id"
              class="mcp-setup-role__platform-role"
            >
              <div class="mcp-setup-role__head">
                <span class="mcp-setup-role__title">{{ platformRole.name }}</span>
                <VcStatus :variant="platformRole.covers ? 'success' : 'warning'">
                  {{ platformRole.covers ? $t("MCP.SETUP.COVERS_ALL") : $t("MCP.SETUP.LACKS_SOME") }}
                </VcStatus>
              </div>
              <VcRow class="mcp-setup-role__row">
                <VcCol>
                  <VcField
                    :label="$t('MCP.SETUP.HOLDERS')"
                    :model-value="platformRole.holderCount"
                  />
                </VcCol>
                <VcCol>
                  <VcField
                    :label="$t('MCP.SETUP.OTHER_PERMISSIONS')"
                    :model-value="platformRole.otherPermissionCount"
                  />
                </VcCol>
              </VcRow>
              <div
                v-if="platformRole.limitedPermissions.length"
                class="mcp-setup-role__group"
              >
                <VcLabel>{{ $t("MCP.SETUP.LIMITED") }}</VcLabel>
                <div class="mcp-setup-role__ids">
                  <code
                    v-for="name in platformRole.limitedPermissions"
                    :key="name"
                    class="mcp-setup-role__id"
                    >{{ name }}</code
                  >
                </div>
              </div>
              <div
                v-if="platformRole.missingPermissions.length"
                class="mcp-setup-role__group"
              >
                <VcLabel>{{ $t("MCP.SETUP.MISSING_PERMISSIONS") }}</VcLabel>
                <div class="mcp-setup-role__ids">
                  <code
                    v-for="name in platformRole.missingPermissions"
                    :key="name"
                    class="mcp-setup-role__id"
                    >{{ name }}</code
                  >
                </div>
              </div>
              <div class="mcp-setup-role__action">
                <!-- the role as stored, its permissions and their limits kept, with the missing ones added -->
                <template v-if="platformRole.updatePayload">
                  <VcButton
                    size="sm"
                    icon="lucide-plus"
                    :disabled="!agentSetup.rights.canUpdateRoles || isWaiting('add', platformRole)"
                    :loading="isRunning('add', platformRole)"
                    @click="addMissing(platformRole)"
                  >
                    {{ $t("MCP.SETUP.ADD_MISSING") }}
                  </VcButton>
                  <VcHint v-if="!agentSetup.rights.canUpdateRoles">{{ $t("MCP.SETUP.ADD_MISSING_NEEDS") }}</VcHint>
                </template>
                <VcButton
                  size="sm"
                  variant="outline"
                  icon="lucide-trash-2"
                  :disabled="!agentSetup.rights.canDeleteRoles || isWaiting('delete', platformRole)"
                  :loading="isRunning('delete', platformRole)"
                  @click="deleteRole(platformRole)"
                >
                  {{ $t("MCP.SETUP.DELETE_ROLE") }}
                </VcButton>
                <VcHint v-if="!agentSetup.rights.canDeleteRoles">{{ $t("MCP.SETUP.DELETE_ROLE_NEEDS") }}</VcHint>
              </div>
            </div>
          </div>
        </VcCard>

        <VcCard :header="$t('MCP.SETUP.PERMISSIONS')">
          <!-- as a role's permissions in Security → Roles; a permission once per module that adds it, and one no
               installed module registers is not saved -->
          <VcDataTable
            :items="permissionRows"
            data-key="key"
          >
            <VcColumn
              id="name"
              :title="$t('MCP.SETUP.PERMISSION')"
              :width="160"
              mobile-role="title"
              always-visible
            >
              <template #body="{ data }">
                <span class="mcp-setup-role__wrap"
                  ><template
                    v-for="(part, index) in wrapParts(data.name)"
                    :key="index"
                    ><wbr v-if="index > 0" />{{ part }}</template
                  ></span
                >
                <VcStatus
                  v-if="data.canBeLimited"
                  variant="info"
                  >{{ $t("MCP.SETUP.CAN_BE_LIMITED") }}</VcStatus
                >
                <VcStatus
                  v-if="!data.isKnown"
                  variant="warning"
                  :title="$t('MCP.SETUP.UNKNOWN_HINT')"
                  >{{ $t("MCP.SETUP.UNKNOWN") }}</VcStatus
                >
              </template>
            </VcColumn>
            <VcColumn
              id="moduleId"
              :title="$t('MCP.SETUP.MODULE')"
              :width="160"
              mobile-role="field"
            >
              <template #body="{ data }">
                <span class="mcp-setup-role__wrap"
                  ><template
                    v-for="(part, index) in wrapParts(data.moduleId ?? $t('MCP.SETUP.PLATFORM'))"
                    :key="index"
                    ><wbr v-if="index > 0" />{{ part }}</template
                  ></span
                >
              </template>
            </VcColumn>
            <VcColumn
              id="reason"
              :title="$t('MCP.SETUP.WHY')"
              mobile-role="field"
              :line-clamp="0"
            >
              <template #body="{ data }">
                <span class="mcp-setup-role__wrap">{{ data.reason }}</span>
              </template>
            </VcColumn>
          </VcDataTable>
        </VcCard>

        <VcCard :header="$t('MCP.SETUP.TOOLS_OPEN')">
          <div class="mcp-setup-role__card">
            <div class="mcp-setup-role__ids">
              <code
                v-for="tool in role.tools"
                :key="tool"
                class="mcp-setup-role__id"
                >{{ tool }}</code
              >
              <span
                v-if="!role.tools.length"
                class="mcp-setup-role__description"
                >{{ $t("MCP.SETUP.NONE") }}</span
              >
            </div>
            <div
              v-if="role.switchedOffTools.length"
              class="mcp-setup-role__group"
            >
              <VcLabel>{{ $t("MCP.SETUP.SWITCHED_OFF") }}</VcLabel>
              <div class="mcp-setup-role__ids">
                <code
                  v-for="tool in role.switchedOffTools"
                  :key="tool"
                  class="mcp-setup-role__id mcp-setup-role__id--off"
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
// A role of Agent setup: what it is for, the platform roles that cover it or were made for it, its permissions and why it
// needs each, and the tools it opens. It shows its part of the page's answer; adding the missing permissions sends the
// platform role the API prepared to the platform, deleting a platform role asks the platform to delete it, and then the
// page reloads the answer.
import { notification, useBlade, usePopup } from "@vc-shell/framework";
import {
  VcBanner,
  VcBlade,
  VcButton,
  VcCard,
  VcCol,
  VcColumn,
  VcContainer,
  VcDataTable,
  VcField,
  VcHint,
  VcLabel,
  VcRow,
  VcStatus,
} from "@vc-shell/framework/ui";
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { mcpApi, platformApi, type McpSetupPlatformRole } from "../api";
import { useChanges } from "../changes";
import { agentSetup } from "../setupState";

defineBlade({
  url: "/mcp-setup-role",
  name: "McpSetupRole",
  permissions: ["mcp:manage"],
  routable: false,
});

const { t } = useI18n({ useScope: "global" });
const { param, callParent } = useBlade();
const { showConfirmation } = usePopup();

const role = computed(() => agentSetup.value?.roles.find((x) => x.id === param.value));

// A permission is listed once per module that adds it, so its row is told apart by both
const permissionRows = computed(() =>
  (role.value?.permissions ?? []).map((permission) => ({
    ...permission,
    key: `${permission.name}|${permission.moduleId ?? ""}`,
  })),
);

// A permission or a module's id may wrap only after a colon or a dot (catalog:products: | create, VirtoCommerce. | Catalog),
// so a narrow column does not cut a word
const wrapParts = (id: string) => id.split(/(?<=[:.])/);

// The change to a platform role: one runs at a time, its button shows the progress and the others wait
type RoleChange = "add" | "delete";
const changeKey = (change: RoleChange, platformRole: McpSetupPlatformRole) => `${change}|${platformRole.id}`;
const changes = useChanges(() => callParent("reload"));
const isRunning = (change: RoleChange, platformRole: McpSetupPlatformRole) => changes.isRunning(changeKey(change, platformRole));
const isWaiting = (change: RoleChange, platformRole: McpSetupPlatformRole) => changes.isWaiting(changeKey(change, platformRole));

// Everyone who holds the platform role gets the permissions at once, so the user confirms them by name. The platform
// replaces the whole role with what it gets, so the role is read again first: a change made in Security since the page
// loaded stays, and the user confirms what is missing now.
async function addMissing(platformRole: McpSetupPlatformRole) {
  await changes.run(changeKey("add", platformRole), async () => {
    const current = (await mcpApi.getSetup()).roles
      .find((x) => x.id === role.value?.id)
      ?.platformRoles.find((x) => x.id === platformRole.id);
    // complete or gone meanwhile: the reload shows it
    if (!current?.updatePayload) return;

    const question = t("MCP.SETUP.CONFIRM_ADD_MISSING", {
      permissions: current.missingPermissions.join(", "),
      role: current.name,
    });
    if (!(await showConfirmation(question))) return;

    const result = await platformApi.saveRole(current.updatePayload);
    if (result.succeeded) notification.success(t("MCP.SETUP.MISSING_ADDED", { role: current.name }), { timeout: 2500 });
    else notification.error((result.errors ?? []).join(" "));
  });
}

// Everyone who holds the platform role loses its permissions, and an agent already signed in keeps them until its token
// renews, so the user confirms it by name
async function deleteRole(platformRole: McpSetupPlatformRole) {
  const question = t("MCP.SETUP.CONFIRM_DELETE_ROLE", { role: platformRole.name, count: platformRole.holderCount });
  if (!(await showConfirmation(question))) return;

  await changes.run(changeKey("delete", platformRole), async () => {
    await platformApi.deleteRole(platformRole.id);
    notification.success(t("MCP.SETUP.ROLE_DELETED", { role: platformRole.name }), { timeout: 2500 });
  });
}
</script>

<style lang="scss">
.mcp-setup-role {
  padding: 20px 22px 36px;
  display: flex;
  flex-direction: column;
  gap: 16px;
  // the text size of the shell's fields and tables; text left unsized would take the shell's larger root size
  font-size: 0.875rem;
  line-height: 1.125rem;

  &__card {
    display: flex;
    flex-direction: column;
    gap: 16px;
    padding: 16px;
  }

  &__row {
    gap: 16px;
  }

  // as a setting's description in Settings
  &__description {
    margin: 0;
    color: var(--neutrals-500);
    font-size: 13px;
    line-height: 1.45;
  }

  // as a setting's title in Settings
  &__title {
    font-weight: 600;
  }

  &__platform-role {
    display: flex;
    flex-direction: column;
    gap: 12px;
    padding: 12px 14px;
    border: 1px solid var(--neutrals-200);
    border-radius: 8px;
  }

  &__head {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }

  &__group {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }

  &__action {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px 12px;
    margin-top: 4px;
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

    &--off {
      text-decoration: line-through;
    }
  }

  // an id wraps after a colon or a dot, as a permission in Security → Roles
  &__wrap {
    white-space: normal;
    overflow-wrap: anywhere;
    word-break: normal;
  }

  @media (max-width: 767px) {
    padding: 12px;

    &__row {
      flex-direction: column;
    }
  }
}
</style>
