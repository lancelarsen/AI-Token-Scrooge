import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import vm from 'node:vm';

const source = await readFile(new URL('../src/AIResetRadar.App/Platforms/Windows/DevinBrowser.cs', import.meta.url), 'utf8');
const zone = 'America/Chicago';

// Execute the embedded scripts with synthetic DOM values and WebView-style JSON results.
function run(name, document) {
    const script = source.match(new RegExp('const string ' + name + ' = """([\\s\\S]*?)"""'))?.[1];
    assert.ok(script, name);
    const result = vm.runInNewContext(script, {
        document,
        Intl: {DateTimeFormat: () => ({resolvedOptions: () => ({timeZone: zone})})}
    });
    return JSON.parse(JSON.stringify(result));
}

function identity(root, ...fields) {
    const includes = (selectors, target) => selectors.split(/,\s*/).includes(target);
    return run('IdentityScript', {
        querySelectorAll: selectors => includes(selectors, root) ? [{
            querySelectorAll: children => fields.filter(([tag]) => includes(children, tag))
                .map(([tag, text, button]) => ({
                    closest: selector => button && includes(selector, 'button') ? {} : null,
                    matches: selector => selector === 'input' && tag.startsWith('input'),
                    innerText: tag.startsWith('input') ? '' : text,
                    value: tag.startsWith('input') ? text : undefined
                }))
        }] : []
    });
}

test('Reads the original profile paragraph and ignores button contents', () => {
    assert.equal(identity('#profile-user-id', ['p', '  user_synthetic  '], ['span', 'icon', true]), 'user_synthetic');
});

test('Reads alternate profile ID fields while ignoring Copy labels', () => {
    assert.equal(identity('[data-testid="profile-user-id"]', ['span', 'Copy'], ['code', 'auth0|sample']), 'auth0|sample');
    assert.equal(identity('[data-testid="user-id"]', ['input[readonly]', 'user_sample']), 'user_sample');
});

test('Rejects conflicting identities, Copy alone and unrelated profile fields', () => {
    assert.equal(identity('#profile-user-id', ['p', 'user_one'], ['code', 'user_two']), null);
    assert.equal(identity('#profile-user-id', ['span', 'Copy']), null);
    assert.equal(identity('#profile-name', ['p', 'user_sample']), null);
});

function usage(text, root = '#main-content') {
    return run('UsageScript', {
        querySelector: selectors => selectors.split(/,\s*/).includes(root) ? {innerText: text} : null
    });
}

test('Reads legacy ACUs and reset in the browser time zone', () => {
    assert.deepEqual(usage('1,001.5 / 2,000 (50.1%) ACUs consumed since Dec 1\nResets 1/1 at 2:00 AM'),
        ['1,001.5', '2,000', '1/1 2:00 AM', zone]);
});

test('Prefers monthly meter over consumption in main', () => {
    assert.deepEqual(usage('Monthly ACUs consumed: 9\nMonthly ACU limit usage 10 / 50', 'main'),
        ['10', '50', '', zone]);
});

test('Preserves unknown allowance and ignores unrelated page content', () => {
    assert.deepEqual(usage('Monthly ACUs consumed: 123', '[role="main"]'), ['123', '', '', zone]);
    assert.equal(usage('Monthly ACUs consumed: 123', 'aside'), null);
    assert.equal(usage('Loading analytics'), null);
});
