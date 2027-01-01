"""Locate safety differences under the fixed compilation settings.

Each comparison uses exact multisets of (path, TS code, UTF-16 start, end).
Only the second native run supplies the reference. A checker error absent
from the public TS diagnostics may still be present in a diagnostic note.
"""
from collections import Counter


def _native(row):
    result = row.get('nativeCompileResult') or {}
    if (result.get('error') or result.get('program') or
            not all(isinstance(result.get(k), list) for k in ('syntax', 'diagnostics'))):
        return 'unmeasured'
    kind = 'syntax' if result['syntax'] else 'semantic' if result['diagnostics'] else 'accepted'
    expected = 'accepted' if kind == 'accepted' else 'rejected'
    return kind if row.get('nativeUnderRill', expected) == expected else 'unmeasured'


def _public(row, lowering):
    # An incomplete or truncated report cannot establish that the compiler
    # omitted a checker error. Retain independent evidence of lowering.
    outcome = row.get('outcome')
    diagnostics = row.get('diagnostics')
    codes = None
    if outcome in ('module', 'refused', 'rejected') and isinstance(diagnostics, list):
        codes = Counter((d['path'], int(d['tsCode'][2:]), d['start'], d['end'])
                        for d in diagnostics if d.get('tsCode'))
    if outcome == 'module':
        return 'module', codes
    if lowering:
        return 'lowering', codes
    if codes is None:
        return 'unmeasured', None
    if row.get('stage') == 'Parse':
        return 'parse', codes
    if codes:
        return 'typescript', codes
    if outcome == 'refused':
        # A project-resolution error can accompany a profile refusal even
        # when there are no top-level TypeScript diagnostics.
        only = diagnostics and all(d.get('refusal') in ('OutOfProfile', 'NotBuiltYet') for d in diagnostics)
        return ('profileOnly' if only else 'profileMixed'), codes
    return 'other', codes


def _rows(counts):
    return [list(item) for item in sorted(counts.elements())]


def stage_details(row):
    """Classify one input. Null differences mean the comparison was unavailable."""
    native = _native(row)
    rejected = native in ('semantic', 'syntax')
    lowering = bool(row.get('enteredLowering')) or row.get('outcome') == 'module'
    public, reported = _public(row, lowering)
    errors = row.get('checkerErrors')
    raw = Counter(map(tuple, errors)) if isinstance(errors, list) else None
    before = row.get('beforeProfileErrors')
    boundary = Counter(map(tuple, before)) if isinstance(before, list) else None
    expected = (Counter(map(tuple, row['nativeCompileResult']['diagnostics']))
                if native == 'semantic' else None)

    def coverage(observed):
        if expected is None or observed is None:
            return 'unmeasured'
        return ('all' if not expected - observed else
                'some' if expected & observed else 'unrelated' if observed else 'none')

    # The module host may have raised a TS error outside the raw checker,
    # and a later profile remedy may retain its code only as a note.
    residual = None
    if raw is not None and expected is not None and boundary is not None:
        # Union by maximum multiplicity. One raw error published in the bag
        # must not cover two identical native errors.
        residual = _rows(expected - (raw | boundary))
    checker = projection = 'unmeasured'
    missing = extra = other_location = omitted = None
    if native == 'syntax':
        # Recovery may alter or suppress semantic diagnostics on either side.
        checker = 'syntax'
    elif native != 'unmeasured' and raw is not None:
        reference = Counter(map(tuple, row['nativeCompileResult']['diagnostics']))
        missing, extra = _rows(reference - raw), _rows(raw - reference)
        # Same code in the same file, different span. This is evidence for
        # triage only and does not cancel an exact miss.
        left, right = (Counter((d[0], d[1]) for d in side) for side in (missing, extra))
        other_location = sum((left & right).values())
        if native == 'accepted':
            checker = 'extra' if raw else 'clean'
        else:
            checker = 'silent' if not raw else 'partial' if missing else 'covered'
    if raw is not None and reported is not None:
        omitted = _rows(raw - reported)
        if not raw:
            projection = 'clean'
        elif not omitted:
            projection = 'reportedAll'
        else:
            projection = 'omittedSome' if raw & reported else 'omittedAll'
    return dict(native=native, checker=checker, missing=missing, extra=extra,
                otherLocation=other_location, projection=projection, omittedFromCompile=omitted,
                public=public, publicCoverage=coverage(reported), reachedLowering=lowering,
                beforeProfileCoverage=coverage(boundary), missingAtBoundary=residual,
                beforeProfileErrorsReachedLowering=bool(boundary) and lowering, unsafeModule=rejected and public == 'module',
                checkerErrorsReachedLowering=bool(raw) and lowering)


def stage_score(rows):
    """Count distinct program hashes. Every scalar and partition counts inputs."""
    inputs = {}
    for row in rows:
        key = row['hash']
        details = stage_details(row)
        if inputs.setdefault(key, details) != details:
            raise ValueError(f'Conflicting compilation observations for {key}')
    observations = inputs.values()

    def counts(items, field, labels):
        totals = Counter(item[field] for item in items)
        return {label: totals[label] for label in labels}

    def outcomes(items):
        return counts(items, 'public', ('parse', 'typescript', 'profileOnly', 'profileMixed', 'other',
                                        'lowering', 'module', 'unmeasured'))

    native = counts(observations, 'native', ('semantic', 'syntax', 'accepted', 'unmeasured'))
    semantic = [d for d in observations if d['native'] == 'semantic']
    rejected = [d for d in observations if d['native'] in ('semantic', 'syntax')]
    accepted = [d for d in observations if d['native'] == 'accepted']
    checker = counts(semantic, 'checker', ('covered', 'partial', 'silent', 'unmeasured'))
    by_checker = {state: outcomes(d for d in semantic if d['checker'] == state) for state in checker}
    def coverage_by_checker(field):
        return {state: counts((d for d in semantic if d['checker'] == state), field,
                              ('all', 'some', 'unrelated', 'none', 'unmeasured'))
                for state in checker}

    measured = [d for d in semantic if d['missingAtBoundary'] is not None]
    projection = counts(observations, 'projection',
                        ('clean', 'reportedAll', 'omittedSome', 'omittedAll', 'unmeasured'))
    return dict(
        distinctInputs=len(inputs), native=native, semantic=checker, semanticByChecker=by_checker,
        withMissing=checker['partial'] + checker['silent'],
        withExtra=sum(bool(d['extra']) for d in semantic),
        otherLocation=sum(bool(d['otherLocation']) for d in semantic),
        projection=projection, publicCoverageByChecker=coverage_by_checker('publicCoverage'),
        beforeProfileByChecker=coverage_by_checker('beforeProfileCoverage'),
        boundary=dict(measured=len(measured), unmeasured=len(semantic) - len(measured),
                      missingInRaw=sum(len(d['missing']) for d in measured),
                      missingAfterBoth=sum(len(d['missingAtBoundary']) for d in measured),
                      withMissing=sum(bool(d['missingAtBoundary']) for d in measured)),
        beforeProfileErrorsReachedLowering=sum(d['beforeProfileErrorsReachedLowering'] for d in observations),
        accepted=counts(accepted, 'checker', ('clean', 'extra', 'unmeasured')),
        syntax=outcomes(d for d in observations if d['native'] == 'syntax'),
        profileOnlyRefusal=sum(d['public'] == 'profileOnly' for d in rejected),
        reachedLowering=sum(d['reachedLowering'] for d in rejected),
        unsafeModules=sum(d['unsafeModule'] for d in rejected),
        # Raw checker errors must independently block lowering, even for a
        # project accepted by native, or when that comparison was unavailable.
        checkerErrorsReachedLowering=sum(d['checkerErrorsReachedLowering'] for d in observations),
        checkerErrorsProducedModule=sum(d['checkerErrorsReachedLowering'] and d['public'] == 'module'
                                        for d in observations),
        unmeasured=sum(d['native'] == 'unmeasured' or d['projection'] == 'unmeasured'
                       for d in observations),
        targets=dict(unsafeModules=0, reachedLowering=0, checkerErrorsReachedLowering=0,
                     checkerErrorsProducedModule=0, beforeProfileErrorsReachedLowering=0, withMissing=0, unmeasured=0),
    )
