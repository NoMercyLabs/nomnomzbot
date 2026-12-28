<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// Platform access: who holds which operator role, the role catalog, and the way in to act as someone.
// An operator assigns or revokes a role, deactivates or reactivates a principal, or acts as a person of a
// channel through the one Act as dialog. Other operators' changes arrive over the admin hub.
import { useLocalStorage } from '@vueuse/core';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import ChevronDown from '~icons/nnz/chevron-down';
import Cross from '~icons/nnz/cross';

import {
  useAssignIamRole,
  useDeactivateIamPrincipal,
  useIamPrincipals,
  useIamRoles,
  useReactivateIamPrincipal,
  useRevokeIamAssignment,
  type IamAssignment,
  type IamPrincipal,
} from '@/api/adminAccess';
import { useCurrentUser } from '@/api/auth';
import DateTime from '@/components/layout/DateTime.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import PersonAvatar from '@/components/layout/PersonAvatar.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import UserName from '@/components/layout/UserName.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useSaasInstance } from '@/composables/useSaasInstance';
import { sortedByText } from '@/lib/order';
import { humanize } from '@/lib/text';
import { actionNameSlug } from '@/views/dashboard/settings/permissions/actionArea';

import AccessScope from './components/AccessScope.vue';
import ActAsDialog from './components/ActAsDialog.vue';

type Step = 'assign' | 'revoke' | 'deactivate';

const { t, te } = useI18n();
const { can } = usePlatformCan();
const { isSaas } = useSaasInstance();
const me = useCurrentUser();

// Roles limit nobody on a self-hosted bot, so the page shows no role there.
const selfHosted = computed<boolean>(() => isSaas.value === false);

// The same role held twice with the same scope and end date reads as one chip with a count.
type HeldGroup = { held: IamAssignment; count: number };

function grouped(held: IamAssignment[]): HeldGroup[] {
  const groups = new Map<string, HeldGroup>();

  for (const item of held) {
    const key = `${item.roleId}|${item.scopeChannelId ?? ''}|${item.expiresAt ?? ''}`;
    const seen = groups.get(key);

    if (seen) {
      seen.count += 1;
    } else {
      groups.set(key, { held: item, count: 1 });
    }
  }

  return [...groups.values()];
}

const hideInactive = useLocalStorage<boolean>('nnz.adminAccess.hideInactive', false);
const step = ref<Step | null>(null);
const target = ref<IamPrincipal | null>(null);
const assignment = ref<IamAssignment | null>(null);
const roleId = ref('');
const expires = ref('');
const reason = ref('');
const failure = ref<string | null>(null);
const choosingActAs = ref(false);

const principals = useIamPrincipals();
const roles = useIamRoles();
const assign = useAssignIamRole();
const revoke = useRevokeIamAssignment();
const deactivate = useDeactivateIamPrincipal();
const reactivate = useReactivateIamPrincipal();

// Principals that share a name get their place among them, so the rows can be told apart.
const ordinals = computed<Map<string, { position: number; total: number }>>(() => {
  const totals = new Map<string, number>();
  const places = new Map<string, { position: number; total: number }>();

  for (const row of visible.value) {
    totals.set(row.name, (totals.get(row.name) ?? 0) + 1);
  }

  const seen = new Map<string, number>();

  for (const row of visible.value) {
    const total = totals.get(row.name) ?? 1;
    const position = (seen.get(row.name) ?? 0) + 1;

    seen.set(row.name, position);

    if (total > 1) {
      places.set(row.id, { position, total });
    }
  }

  return places;
});

const principalState = usePanelState(principals, (rows) =>
  rows.length === 0);
const roleState = usePanelState(roles, (rows) =>
  rows.length === 0);

// The keys of a role in key order, so the keys for one purpose stand together.
const inOrder = (keys: string[]): string[] => sortedByText(keys, (key) => key);

// What a key allows. A key the bot adds later, with no words here yet, shows the key alone.
function aboutPermission(key: string): string | undefined {
  const message = `dashboard.admin.access.permissionAbout.${actionNameSlug(key)}`;

  return te(message)
    ? t(message)
    : undefined;
}

type PrincipalSort = 'name' | 'roles' | 'expires';

const sort = useListSortControl<PrincipalSort>('admin-access', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'roles',
    label: t('dashboard.admin.access.sort.roles'),
    newestFirst: true,
  },
  {
    value: 'expires',
    label: t('dashboard.admin.access.principals.expires'),
    newestFirst: true,
  },
]);

const sortControl = computed(() => {
  const control = sort.control.value;

  return selfHosted.value
    ? { ...control, options: control.options.filter((option) => option.value !== 'roles') }
    : control;
});

// A saved sort on roles would leave the self-hosted list sorted by a key it does not offer.
watch(
  selfHosted,
  (hidesRoles) => {
    if (hidesRoles && sort.key.value === 'roles') {
      sort.key.value = 'name';
    }
  },
  { immediate: true },
);

// A principal that never expires counts as the earliest.
const visible = computed<IamPrincipal[]>(() => {
  const rows = principals.data.value ?? [];
  const shown = hideInactive.value
    ? rows.filter((row) => row.isActive)
    : rows;

  return sort.sorted(shown, (row, key) => {
    switch (key) {
      case 'roles':
        return row.activeAssignments.length;
      case 'expires':
        return row.expiresAt
          ? Date.parse(row.expiresAt)
          : 0;
      case 'name':
        return row.name;
    }
  });
});

const pending = computed(
  () => assign.isPending.value || revoke.isPending.value || deactivate.isPending.value,
);

// Acting as someone opens a support session first, so it takes both keys.
const canActAs = computed<boolean>(() => can('tenant:access') && can('user:impersonate'));

const name = computed<string>(() => target.value?.name ?? '');
const roleName = computed<string>(() => humanize(assignment.value?.roleName ?? ''));

const dialogTitle = computed<string>(() => {
  if (step.value === null)
    return '';

  return t(`dashboard.admin.access.${step.value}.title`, {
    name: name.value,
    role: roleName.value,
  });
});

const dialogAction = computed<string>(() =>
  step.value
    ? t(`dashboard.admin.access.${step.value}.action`)
    : '',
);

// The consequence is shown before the operator confirms, counted from the real active roles.
const consequence = computed<string | undefined>(() => {
  if (step.value === 'revoke')
    return t('dashboard.admin.access.revoke.consequence', {
      name: name.value,
      role: roleName.value,
    });

  if (step.value !== 'deactivate')
    return undefined;

  if (selfHosted.value)
    return t('dashboard.admin.access.deactivate.consequenceSelfHost', { name: name.value });

  const count = target.value?.activeAssignments.length ?? 0;

  return t('dashboard.admin.access.deactivate.consequence', { name: name.value, count });
});

function isOwn(principal: IamPrincipal): boolean {
  return !!principal.userId && principal.userId === me.data.value?.id;
}

// The bot refuses to deactivate the account that asks, so the own row does not offer it.
function canDeactivate(principal: IamPrincipal): boolean {
  return principal.isActive && !isOwn(principal);
}

// The own row on a self-hosted bot has nothing to press: no role to assign and no Deactivate.
function hasActions(principal: IamPrincipal): boolean {
  return !selfHosted.value || !principal.isActive || canDeactivate(principal);
}

function shownRoles(principal: IamPrincipal): HeldGroup[] {
  return selfHosted.value
    ? []
    : grouped(principal.activeAssignments);
}

const ownAccount = computed<boolean>(
  () => step.value === 'revoke' && target.value !== null && isOwn(target.value),
);

const error = computed<string | undefined>(() => failure.value ?? undefined);

function open(next: Step, principal: IamPrincipal, held: IamAssignment | null = null): void {
  target.value = principal;
  assignment.value = held;
  roleId.value = '';
  expires.value = '';
  reason.value = '';
  failure.value = null;
  step.value = next;
}

function close(): void {
  step.value = null;
}

function reasonOrNull(): string | null {
  const trimmed = reason.value.trim();

  return trimmed === ''
    ? null
    : trimmed;
}

// The datetime-local field holds the operator's local time; the API takes an instant.
function expiresOrNull(): string | null {
  return expires.value === ''
    ? null
    : new Date(expires.value).toISOString();
}

function run(current: Step): Promise<void> {
  const note = reasonOrNull();

  if (current === 'assign')
    return assign.mutateAsync({
      principalId: target.value!.id,
      roleId: roleId.value,
      expiresAt: expiresOrNull(),
      reason: note,
    });

  if (current === 'revoke')
    return revoke.mutateAsync({ id: assignment.value!.id, reason: note });

  return deactivate.mutateAsync({ id: target.value!.id, reason: note });
}

async function submit(): Promise<void> {
  const current = step.value;

  if (current === null) return;

  if (current === 'assign' && roleId.value === '') return;

  try {
    await run(current);
    step.value = null;
  } catch {
    failure.value = t('dashboard.admin.access.failed');
  }
}

</script>

<template>
  <PageHeader :title="$t('dashboard.admin.access.title')" :crumb="$t('dashboard.admin.crumb')" />
  <PageBody data-page-body>
    <LabeledSwitch
      v-model="hideInactive"
      data-hide-inactive
      data-page-inset
      :label="$t('dashboard.admin.access.hideInactive')"
      :help="$t('dashboard.admin.access.hideInactiveHelp')"
    />

    <PanelCard
      class="shrink-0"
      pad
      tier="lead"
      :title="$t('dashboard.admin.access.principals.title')"
      :description="
        selfHosted
          ? $t('dashboard.admin.access.principals.descriptionSelfHost')
          : $t('dashboard.admin.access.principals.description')
      "
      :state="principalState"
      :error="principals.error.value"
      :empty-text="$t('dashboard.admin.access.principals.empty')"
      :error-text="$t('dashboard.admin.access.principals.error')"
      @retry="principals.refetch()"
    >
      <template #actions>
        <ListSort v-bind="sortControl" :row-count="visible.length" />
      </template>
      <RowGroup>
        <SummaryRow
          v-for="row in visible"
          :key="row.id"
          data-principal-row
          stack
          :title="row.name"
        >
          <template #leading>
            <PersonAvatar :name="row.name" :image-url="row.profileImageUrl" class="self-start" />
          </template>
          <template #title>
            <UserName :user-id="row.userId" :name="row.name" class="block truncate" />
          </template>
          <template #meta>
            <span v-if="row.username" data-principal-username class="block wrap-anywhere">
              {{ $t("profile.handle", { name: row.username }) }}
            </span>
            <span
              v-if="ordinals.get(row.id)"
              data-principal-ordinal
              class="block"
            >{{ $t("dashboard.admin.access.principals.ordinal", ordinals.get(row.id)!) }}</span>
            <span class="block">
              {{
                row.principalType === 0
                  ? $t("dashboard.admin.access.principals.employee")
                  : $t("dashboard.admin.access.principals.serviceAccount")
              }}
            </span>
            <span v-if="row.expiresAt" data-principal-expires class="block">
              {{ $t("dashboard.admin.access.principals.expires") }}
              <DateTime :value="row.expiresAt" />
            </span>
            <span
              v-if="!selfHosted || !row.isActive"
              data-principal-chips
              class="flex flex-wrap items-center gap-2 pt-2 text-foreground"
            >
              <StatusBadge
                v-if="!row.isActive"
                tone="off"
                :label="$t('dashboard.admin.access.principals.inactive')"
              />
              <span
                v-else-if="row.activeAssignments.length === 0"
                class="text-xs text-muted-foreground"
              >{{ $t("dashboard.admin.access.principals.noRoles") }}</span>
              <span
                v-for="{ held, count } in shownRoles(row)"
                :key="held.id"
                data-assignment
                class="inline-flex min-h-9 flex-wrap items-center gap-x-1 rounded-md border border-border pr-0.5 pl-2 text-xs"
              >
                <span class="whitespace-nowrap">{{ humanize(held.roleName) }}</span>
                <span v-if="count > 1" data-assignment-count class="text-muted-foreground">{{
                  $t("dashboard.admin.access.principals.times", { count })
                }}</span>
                <span v-if="held.scopeChannelId" data-assignment-scope class="text-muted-foreground">
                  <AccessScope :channel-id="held.scopeChannelId" />
                </span>
                <span v-if="held.expiresAt" data-assignment-expires class="text-muted-foreground">
                  {{ $t("dashboard.admin.access.principals.expires") }}
                  <DateTime :value="held.expiresAt" />
                </span>
                <Button
                  v-if="can('iam:manage')"
                  variant="ghost"
                  size="icon"
                  data-revoke
                  :aria-label="$t('dashboard.admin.access.actions.revoke', { role: humanize(held.roleName) })"
                  @click="open('revoke', row, held)"
                >
                  <Cross class="size-5" aria-hidden="true" />
                </Button>
              </span>
            </span>
          </template>
          <template v-if="can('iam:manage') && hasActions(row)" #trailing>
            <template v-if="row.isActive">
              <Button
                v-if="!selfHosted"
                variant="outline"
                data-assign
                @click="open('assign', row)"
              >{{ $t("dashboard.admin.access.actions.assign") }}</Button>
              <Button
                v-if="canDeactivate(row)"
                variant="outline"
                class="text-destructive"
                data-deactivate
                @click="open('deactivate', row)"
              >{{ $t("dashboard.admin.access.actions.deactivate") }}</Button>
            </template>
            <Button
              v-else
              variant="outline"
              data-reactivate
              :loading="reactivate.isPending.value && reactivate.variables.value === row.id"
              :disabled="reactivate.isPending.value"
              @click="reactivate.mutate(row.id)"
            >{{ $t("dashboard.admin.access.actions.reactivate") }}</Button>
          </template>
        </SummaryRow>
      </RowGroup>
      <InlineNotice
        v-if="reactivate.isError.value"
        tone="error"
        compact
        data-reactivate-failure
        class="mt-3"
      >
        {{ $t("dashboard.admin.access.failed") }}
      </InlineNotice>
    </PanelCard>

    <PanelCard
      v-if="!selfHosted"
      class="shrink-0"
      pad
      :title="$t('dashboard.admin.access.roles.title')"
      :description="$t('dashboard.admin.access.roles.description')"
      :state="roleState"
      :error="roles.error.value"
      :empty-text="$t('dashboard.admin.access.roles.empty')"
      :error-text="$t('dashboard.admin.access.roles.error')"
      @retry="roles.refetch()"
    >
      <RowGroup>
        <Collapsible v-for="role in roles.data.value ?? []" :key="role.id" data-role-row>
          <CollapsibleTrigger as-child>
            <SummaryRow
              pick
              data-role-toggle
              class="group -outline-offset-2!"
              :title="humanize(role.name)"
              :detail="role.description ?? undefined"
            >
              <template #leading>
                <ChevronDown
                  class="size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
                  aria-hidden="true"
                />
              </template>
              <template #end>
                <!-- A phone stacks the badge over the count, so the role name keeps its room. -->
                <span class="flex shrink-0 flex-col items-end gap-1 sm:flex-row sm:items-center sm:gap-3">
                  <span data-role-badge class="flex justify-end sm:w-24">
                    <Badge v-if="role.isSystem" variant="outline">{{
                      $t("dashboard.admin.access.roles.system")
                    }}</Badge>
                  </span>
                  <span
                    data-role-count
                    class="text-right text-xs whitespace-nowrap text-muted-foreground sm:w-28"
                  >
                    {{
                      $t("dashboard.admin.access.roles.permissions", { count: role.permissionKeys.length })
                    }}
                  </span>
                </span>
              </template>
            </SummaryRow>
          </CollapsibleTrigger>
          <CollapsibleContent>
            <ul class="grid gap-3 pt-1 pr-(--row-pad-x) pb-3 pl-[calc(var(--row-pad-x)+(--spacing(7)))]">
              <li v-for="key in inOrder(role.permissionKeys)" :key="key" :data-permission="key">
                <p v-if="aboutPermission(key)" data-permission-about class="text-sm text-balance">
                  {{ aboutPermission(key) }}
                </p>
                <p class="font-mono text-xs wrap-anywhere text-muted-foreground">{{ key }}</p>
              </li>
            </ul>
          </CollapsibleContent>
        </Collapsible>
      </RowGroup>
    </PanelCard>

    <PanelCard
      v-if="canActAs"
      class="shrink-0"
      pad
      :title="$t('dashboard.admin.actAs.panelTitle')"
      :description="$t('dashboard.admin.actAs.panelDescription')"
    >
      <Button v-if="canActAs" variant="outline" data-act-as @click="choosingActAs = true">
        {{ $t("dashboard.admin.actAs.open") }}
      </Button>
    </PanelCard>
    <ActAsDialog v-if="canActAs && choosingActAs" :channel="null" @close="choosingActAs = false" />

    <FormDialog
      :open="step !== null"
      :title="dialogTitle"
      :description="consequence"
      :action="dialogAction"
      :destructive="step === 'deactivate' || step === 'revoke'"
      :pending="pending"
      :error="error"
      @update:open="close"
      @submit="submit"
    >
      <div class="grid gap-3">
        <div v-if="target?.username" data-target-person class="flex items-center gap-2 text-sm">
          <PersonAvatar :name="target.name" :image-url="target.profileImageUrl" />
          <span class="min-w-0 wrap-anywhere">
            {{ $t("profile.handle", { name: target.username }) }}
          </span>
        </div>
        <p v-if="target && ordinals.get(target.id)" data-target-ordinal class="flex flex-wrap gap-x-2 text-sm">
          <span class="font-medium">{{ target.name }}</span>
          <span>{{ $t("dashboard.admin.access.principals.ordinal", ordinals.get(target.id)!) }}</span>
        </p>
        <InlineNotice v-if="ownAccount" data-self-warning tone="error" compact>
          {{ $t("dashboard.admin.access.selfWarning") }}
        </InlineNotice>
        <Field v-if="step === 'assign'">
          <FieldLabel for="access-role">{{ $t("dashboard.admin.access.assign.role") }}</FieldLabel>
          <Select v-model="roleId">
            <SelectTrigger id="access-role" data-field-role class="w-full">
              <SelectValue :placeholder="$t('dashboard.admin.access.assign.pickRole')" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem v-for="role in roles.data.value ?? []" :key="role.id" :value="role.id">
                {{ humanize(role.name) }}
              </SelectItem>
            </SelectContent>
          </Select>
        </Field>
        <Field v-if="step === 'assign'">
          <FieldLabel for="access-expires">
            {{ $t("dashboard.admin.access.assign.expires") }}
            <FieldInfo>{{ $t("dashboard.admin.access.assign.expiresHelp") }}</FieldInfo>
          </FieldLabel>
          <Input id="access-expires" v-model="expires" type="datetime-local" data-field-expires />
        </Field>
        <Field>
          <FieldLabel for="access-reason">{{ $t("dashboard.admin.access.reason") }}</FieldLabel>
          <Input id="access-reason" v-model="reason" data-field-reason />
        </Field>
      </div>
    </FormDialog>
  </PageBody>
</template>
