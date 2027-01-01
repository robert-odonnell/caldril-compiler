//
//  Heavily inspired by signal.ts from [https://github.com/ryansolid/solid]
//  and by extension S.js [https://github.com/adamhaile/S]
//
// See:
// https://indepth.dev/posts/1269/finding-fine-grained-reactive-programming#how-it-works
// https://levelup.gitconnected.com/finding-fine-grained-reactive-programming-89741994ddee?source=friends_link&sk=31c66a70c1dce7dd5f3f4229423ad127#4543
//

enum Status {
  OK,
  Pending,
  Stale,
}

/**
 * Type for the closure's value equality predicate.
 *
 * @typeParam T - Type of the values being compared for
 *              equality.
 *
 * @remarks
 * Conceptually this function should be equivalent
 * to: `lhs === rhs`
 *
 * @param lhs   - left hand side value
 * @param rhs   - right hand side value
 * @returns     - `true` if values are considered
 *                equal; `false` otherwise.
 */
type EqualFn<T> = (lhs: T, rhs: T) => boolean
type GetterFn<T> = () => T
type SetterFn<T> = (value: T) => T
type UnsubscribeFn = () => void
type UpdateFn<T> = (value?: T) => T

type InputPair<T> = [GetterFn<T>, SetterFn<T>]

type Options = {
  name: string
}

// A single graph node keeps the links available without structural casts.
// Inputs never refresh and callbacks have no dependents.
type GraphNode = {
  name?: string
  refresh: () => void
  pure: boolean
  derived: boolean
  status: Status
  subjects: Set<GraphNode>
  observers: Set<GraphNode>
}

type Signal<T> = GraphNode & {
  value?: T
  equalFn?: EqualFn<T>
  updateFn?: UpdateFn<T>
}

const defaultEqual = <T>(lhs: T, rhs: T): boolean => lhs === rhs

function selectEqualFn<T>(
  equal: boolean | EqualFn<T> | undefined
): EqualFn<T> | undefined {
  if (typeof equal === 'function') return equal

  if (equal === true) return (lhs: T, rhs: T) => defaultEqual(lhs, rhs)

  return undefined
}

// module context values
let activeObserver: GraphNode | undefined
let updateQueue: GraphNode[] | undefined
let callbackQueue: GraphNode[] | undefined

function link(subject: GraphNode, observer: GraphNode): void {
  observer.subjects.add(subject)
  subject.observers.add(observer)
}

function unsubscribe(observer: GraphNode): void {
  observer.subjects.forEach((sub) => {
    sub.observers.delete(observer)
  })
}

function makeUnsubscribe(observer: GraphNode | undefined): UnsubscribeFn {
  return (): void => {
    if (observer === undefined) return
    const o = observer
    observer = undefined

    unsubscribe(o)
  }
}

function prepareForUpdate(observer: GraphNode): void {
  if (observer.pure && observer.status !== Status.Pending) {
    markDeepObservers(observer)
  }
  observer.status = Status.Stale

  if (observer.pure) updateQueue!.push(observer)
  else callbackQueue!.push(observer)
}

function markDeep(observer: GraphNode): void {
  if (observer.status === Status.OK) {
    observer.status = Status.Pending
    if (observer.pure) markDeepObservers(observer)
  }
}

function markDeepObservers(subject: GraphNode): void {
  subject.observers.forEach(markDeep)
}

function runUpdates(prepareUpdates: () => void): void {
  if (updateQueue !== undefined) return prepareUpdates()

  const updates: GraphNode[] = []
  updateQueue = updates

  const delayCallbacks = callbackQueue !== undefined
  const callbacks: GraphNode[] = callbackQueue ?? []
  callbackQueue = callbacks

  prepareUpdates()
  updateQueued(updates)
  updateQueue = undefined

  if (delayCallbacks) return

  updateQueued(callbacks)
  callbackQueue = undefined
}

function updateQueued(queued: GraphNode[]): void {
  for (let i = 0; i < queued.length; i++) {
    updateViaStatus(queued[i], true)
  }
}

function updateViaStatus(
  observer: GraphNode,
  saveQueue: boolean = false
): void {
  switch (observer.status) {
    case Status.Pending: {
      if (saveQueue !== true) {
        updateDeepStaleSubjects(observer)
      } else {
        const prevUpdate = updateQueue
        updateQueue = undefined
        updateDeepStaleSubjects(observer)
        updateQueue = prevUpdate
      }
      break
    }
    case Status.Stale:
      observer.refresh()
      break
  }
}

function updateDeep(subject: GraphNode): void {
  if (subject.derived) updateViaStatus(subject)
}

function updateDeepStaleSubjects(observer: GraphNode): void {
  observer.subjects.forEach(updateDeep)
}

function updateObserver<T>(observer: Signal<T>): void {
  unsubscribe(observer)
  const prevObserver = activeObserver
  activeObserver = observer

  observer.status = Status.OK
  const update = observer.updateFn
  if (update === undefined) throw new Error("An input cannot be refreshed")
  const nextValue = update(observer.value)
  if (observer.pure) writeSubject(observer, nextValue)
  else observer.value = nextValue

  activeObserver = prevObserver
}

function readSubject<T>(subject: Signal<T>): T {
  if (subject.derived && subject.status !== Status.OK) {
    const updates = updateQueue
    updateQueue = undefined
    updateViaStatus(subject)
    updateQueue = updates
  }
  if (activeObserver !== undefined) link(subject, activeObserver)

  return subject.value!
}

function writeSubject<T>(subject: Signal<T>, value: T): T {
  const previous = subject.value
  if (subject.equalFn !== undefined && Boolean(previous) &&
      subject.equalFn(previous!, value))
    return value

  subject.value = value

  if (subject.observers.size !== 0) {
    runUpdates(() => subject.observers.forEach(prepareForUpdate))
  }

  return subject.value
}

/**
 * Creates an input closure. The value is accessed
 * via the accessor and changed via the
 * mutator returned as part an `InputPair<T>`.
 *
 * @typeParam T   - Type of the closure's value.
 *                By extension the type of the return
 *                value of the accessor and the type
 *                of the mutator's single argument.
 *
 * @param value   - Input closure's initial value.
 * @param equal   - By default the current and previous
 *                values are not compared so invoking
 *                the mutator with identical values
 *                will trigger updates on any
 *                subscribers. When `true` is
 *                specified the
 *                {@link https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Operators/Strict_equality | strict equality operator}
 *                is used to compare values and
 *                mutations with unchanging values
 *                **are** suppressed.
 *                When `T` is a structural type
 *                it is necessary to provide a
 *                `(a: T, b: T) => boolean` comparison
 *                predicate instead.
 * @param options - Holder object for relevant options.
 *                Assigning a `name` to a subject can
 *                be useful during debugging.
 * @returns       - An `InputPair<T>`. The 1st
 *                element is the accessor (getter
 *                function), the 2nd element is
 *                the mutator (setter function).
 */
function createInput<T>(
  value: T,
  equal?: boolean | EqualFn<T>,
  options?: Options
): InputPair<T> {
  const subject: Signal<T> = {
    derived: false,
    refresh: () => {},
    pure: false,
    subjects: new Set<GraphNode>(),
    status: Status.OK,
    name: options?.name,
    observers: new Set<GraphNode>(),
    value,
    equalFn: selectEqualFn(equal),
  }

  return [
    (): T => readSubject(subject),
    (next: T): T => writeSubject(subject, next),
  ]
}

/**
 * Creates a computed (derived) closure with the
 * supplied function which computes the current value
 * of the closure.
 *
 * @typeParam T   - Type of the closure's value.
 *                By extension the type of the value
 *                returned by the update function and
 *                of the value
 *                accepted by the function.
 *
 * @param updateFn - Update function. This function
 *                 references one or more accessors of
 *                 other subjects. It **should not**
 *                 perform side effects. It is expected
 *                 to return a value which will be the
 *                 value of the closure until the next
 *                 update. The closure's value is
 *                 supplied to this update function
 *                 on the next update.
 * @param value    - Initial value that is passed to
 *                 `updateFn` when it executes for the
 *                 first time.
 * @param equal    - By default the current and previous
 *                 values are not compared so updates
 *                 will be triggered even if the value
 *                 doesn't _change_. When `true` is
 *                 specified the
 *                 {@link https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Operators/Strict_equality | strict equality operator}
 *                 is used to compare values and updates
 *                 with identical values **are**
 *                 suppressed. When `T` is a structural
 *                 type it is necessary to provide a
 *                 `(a: T, b: T) => boolean` comparison
 *                 predicate instead.
 * @param options  - Holder object for relevant options.
 *                 Assigning a `name` to a subject can
 *                 be useful during debugging.
 * @returns        - The accessor to the closure's
 *                 value (getter function). Retrieves
 *                 the closure's current value. Used by
 *                 observers (or more accurately their
 *                 update function) to obtain the
 *                 value (and to subscribe for
 *                 updates).
 */
function createComputed<T>(
  updateFn: UpdateFn<T>,
  value?: T,
  equal?: boolean | EqualFn<T>,
  options?: Options
): GetterFn<T> {
  const computed: Signal<T> = {
    derived: true,
    refresh: () => updateObserver(computed),
    name: options?.name,
    observers: new Set<GraphNode>(),
    value,
    equalFn: selectEqualFn(equal),
    updateFn,
    status: Status.Stale,
    pure: true,
    subjects: new Set<GraphNode>(),
  }
  updateObserver(computed)
  return (): T => readSubject(computed)
}

/**
 * Creates a callback closure with the supplied
 * function which is expected to perform side effects.
 *
 * @typeParam T    - Type of the closure's value.
 *                 By extension the type of the value
 *                 returned by the callback function
 *                 and of the value accepted by the
 *                 function.
 *
 * @param updateFn - Callback function. This function
 *                 references one or more accessors of
 *                 subjects. It may perform side effects.
 *                 It will also be passed the
 *                 value that it returned the last time it
 *                 was invoked.
 * @param value    - Initial value that is passed to
 *                 `updateFn` when it executes for
 *                  the first time.
 * @returns        - The `unsubscribe` function. Once
 *                 invoked the callback closure will
 *                 stop receiving updates from the
 *                 subjects it subscribed to.
 */
function createCallback<T>(updateFn: UpdateFn<T>, value?: T): UnsubscribeFn {
  const o: Signal<T> = {
    derived: false,
    observers: new Set<GraphNode>(),
    refresh: () => updateObserver(o),
    value,
    updateFn,
    status: Status.Stale,
    pure: false,
    subjects: new Set<GraphNode>(),
  }

  if (callbackQueue) callbackQueue.push(o)
  else updateObserver(o)

  return makeUnsubscribe(o)
}

export { createInput, createComputed, createCallback }
