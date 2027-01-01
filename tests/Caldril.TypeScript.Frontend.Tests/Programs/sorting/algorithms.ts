export type Compare<T> = (a: T, b: T) => number;

export class Counter {
  comparisons = 0;

  wrap<T>(compare: Compare<T>): Compare<T> {
    return (a, b) => {
      this.comparisons++;
      return compare(a, b);
    };
  }
}

function swap<T>(items: T[], i: number, j: number): void {
  const tmp = items[i];
  items[i] = items[j];
  items[j] = tmp;
}

export function bubbleSort<T>(input: readonly T[], compare: Compare<T>): T[] {
  const items = input.slice();
  for (let end = items.length - 1; end > 0; end--) {
    let swapped = false;
    for (let i = 0; i < end; i++) {
      if (compare(items[i], items[i + 1]) > 0) {
        swap(items, i, i + 1);
        swapped = true;
      }
    }
    if (!swapped) {
      break;
    }
  }
  return items;
}

export function insertionSort<T>(input: readonly T[], compare: Compare<T>): T[] {
  const items = input.slice();
  for (let i = 1; i < items.length; i++) {
    const current = items[i];
    let j = i - 1;
    while (j >= 0 && compare(items[j], current) > 0) {
      items[j + 1] = items[j];
      j--;
    }
    items[j + 1] = current;
  }
  return items;
}

export function selectionSort<T>(input: readonly T[], compare: Compare<T>): T[] {
  const items = input.slice();
  for (let i = 0; i < items.length - 1; i++) {
    let min = i;
    for (let j = i + 1; j < items.length; j++) {
      if (compare(items[j], items[min]) < 0) {
        min = j;
      }
    }
    if (min !== i) {
      swap(items, i, min);
    }
  }
  return items;
}

export function mergeSort<T>(input: readonly T[], compare: Compare<T>): T[] {
  if (input.length <= 1) {
    return input.slice();
  }
  const middle = Math.floor(input.length / 2);
  const left = mergeSort(input.slice(0, middle), compare);
  const right = mergeSort(input.slice(middle), compare);
  const merged: T[] = [];
  let i = 0;
  let j = 0;
  while (i < left.length && j < right.length) {
    if (compare(left[i], right[j]) <= 0) {
      merged.push(left[i++]);
    } else {
      merged.push(right[j++]);
    }
  }
  while (i < left.length) {
    merged.push(left[i++]);
  }
  while (j < right.length) {
    merged.push(right[j++]);
  }
  return merged;
}

export function quickSort<T>(input: readonly T[], compare: Compare<T>): T[] {
  const items = input.slice();
  const partition = (low: number, high: number): number => {
    const pivot = items[Math.floor((low + high) / 2)];
    let i = low;
    let j = high;
    while (i <= j) {
      while (compare(items[i], pivot) < 0) {
        i++;
      }
      while (compare(items[j], pivot) > 0) {
        j--;
      }
      if (i <= j) {
        swap(items, i, j);
        i++;
        j--;
      }
    }
    return i;
  };
  const sort = (low: number, high: number): void => {
    if (low >= high) {
      return;
    }
    const index = partition(low, high);
    sort(low, index - 1);
    sort(index, high);
  };
  sort(0, items.length - 1);
  return items;
}

export function heapSort<T>(input: readonly T[], compare: Compare<T>): T[] {
  const items = input.slice();
  const siftDown = (start: number, end: number): void => {
    let root = start;
    while (2 * root + 1 <= end) {
      let child = 2 * root + 1;
      if (child + 1 <= end && compare(items[child], items[child + 1]) < 0) {
        child++;
      }
      if (compare(items[root], items[child]) >= 0) {
        return;
      }
      swap(items, root, child);
      root = child;
    }
  };
  for (let start = Math.floor(items.length / 2) - 1; start >= 0; start--) {
    siftDown(start, items.length - 1);
  }
  for (let end = items.length - 1; end > 0; end--) {
    swap(items, 0, end);
    siftDown(0, end - 1);
  }
  return items;
}

export function isSorted<T>(items: readonly T[], compare: Compare<T>): boolean {
  for (let i = 1; i < items.length; i++) {
    if (compare(items[i - 1], items[i]) > 0) {
      return false;
    }
  }
  return true;
}

export function binarySearch<T>(items: readonly T[], target: T, compare: Compare<T>): number {
  let low = 0;
  let high = items.length - 1;
  while (low <= high) {
    const mid = (low + high) >>> 1;
    const order = compare(items[mid], target);
    if (order === 0) {
      return mid;
    }
    if (order < 0) {
      low = mid + 1;
    } else {
      high = mid - 1;
    }
  }
  return -(low + 1);
}
