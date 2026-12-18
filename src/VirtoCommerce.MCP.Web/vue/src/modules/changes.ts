import { notification, useAsync } from "@vc-shell/framework";
import { ref } from "vue";

// The changes a page sends to the platform's endpoints, one at a time: the running change's button shows the progress and
// the others wait. A change that fails shows the platform's error, and the page reloads after each change.
export function useChanges(reload: () => Promise<unknown>) {
  const runningKey = ref<string>();

  const { loading, action } = useAsync(async (change?: { key: string; request: () => Promise<void> }) => {
    runningKey.value = change!.key;
    try {
      await change!.request();
    } catch (error) {
      notification.error((error as Error).message);
    }
    await reload();
  });

  return {
    /** Sends the change of the key: the button of the key shows the progress */
    run: (key: string, request: () => Promise<void>) => action({ key, request }),
    isRunning: (key: string) => loading.value && runningKey.value === key,
    isWaiting: (key: string) => loading.value && runningKey.value !== key,
  };
}
