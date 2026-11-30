const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const { createInterface } = require('node:readline');

const [exe, site, run] = process.argv.slice(2);
const child = spawn(exe, [site], { stdio: ['pipe', 'pipe', 'inherit'], windowsHide: true });
const lines = createInterface({ input: child.stdout })[Symbol.asyncIterator]();
const page = 'NORM_ReportingReview.aspx';
const query = 'run=' + run + '&check=GOING-CONCERN';
const reviewer = 'Review and approve fixture';
const preparer = 'Disclosure LocalDB preparer';
const cookies = new Map();

async function request(identity, method = 'GET', form, target = page, search = query) {
    const response = lines.next();
    child.stdin.write(JSON.stringify({
        Page: target, Identity: identity, Method: method, Query: search, Cookie: cookies.get(identity),
        Form: form && new URLSearchParams(form).toString()
    }) + '\n');
    const line = await response;
    assert.ok(!line.done, 'The Web Forms host exited before responding');
    const result = JSON.parse(line.value);
    assert.ok(!result.Error, result.Error);
    if (result.Headers['Set-Cookie']) cookies.set(identity, result.Headers['Set-Cookie'].split(';')[0]);
    return result;
}

function hidden(body, name) {
    const match = body.match(new RegExp('name="' + name + '" value="([^"]*)"'));
    assert.ok(match, 'Expected form field ' + name);
    return match[1];
}

async function test() {
    const review = await request(reviewer);
    assert.equal(review.Status, 200);
    assert.match(review.Body, /Review findings register/);
    assert.match(review.Body, /href="NORM_ReportingReview\.aspx\?run=\d+&amp;check=GOING-CONCERN#finding-\d+"/);
    assert.match(review.Body, /Supporting evidence/);
    assert.match(review.Body, /reporting version changed; refresh response/);
    assert.match(review.Body, /Latest current record/);
    assert.doesNotMatch(review.Body, /Record supporting evidence|Record response/);
    const form = { action: 'Raise', finding: 0, check: 'GOING-CONCERN', type: 'Review comment',
        reason: 'Hosted fixture comment', csrf: hidden(review.Body, 'csrf'), version: hidden(review.Body, 'version') };
    assert.equal((await request(reviewer, 'POST', { ...form, csrf: 'forged' })).Status, 403);
    assert.equal((await request(reviewer, 'POST', { ...form, action: 'Submit' })).Status, 403);
    assert.equal((await request(reviewer, 'GET', null, 'NORM_Reporting.aspx', 'run=' + run + '&evidence=1')).Status, 403);
    const posted = await request(reviewer, 'POST', form);
    assert.equal(posted.Status, 302, (posted.Body.match(/<p role="status">(.*?)<\/p>/) || [])[1]);
    const preparation = await request(preparer);
    assert.equal(preparation.Status, 200);
    assert.match(preparation.Body, /Hosted fixture comment/);
    assert.match(preparation.Body, /Open (?:&#183;|\u00b7) preparer action required/);
    assert.match(preparation.Body, /Record supporting evidence/);
    assert.match(preparation.Body, /Record response/);
    assert.equal((await request('Wrong stream fixture')).Status, 403);
    console.log('PASS hosted Web Forms: reviewer-only evidence and register, linked findings, authenticated POST, forged token and direct write denial.');
}

test().catch(error => { console.error(error); process.exitCode = 1; }).finally(() => child.stdin.end());
