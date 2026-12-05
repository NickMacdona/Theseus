// SessionStart hooks: put the method's standing rules, its branch conventions, its decide, record or park ladder and its
// coding rules into the session, read from method/ so the rules are written once. Plain stdout is added to the session's
// context; Claude Code caps each hook's output at 10,000 characters, measured hook by hook, so the rules are three hooks:
// "standing" (the rules and the branch conventions), "ladder", and "coding" (method/coding-rules.md whole). The suite
// checks each part fits. Where a rule came from stays in README.md only: a rule's closing citation in parentheses, and a
// section's opening paragraph of history.

const fs = require('fs');
const path = require('path');

const root = path.resolve(__dirname, '..', '..');

function section(text, heading) {
    const start = text.indexOf(`\n## ${heading}`);
    if (start < 0) {
        return '';
    }
    const next = text.indexOf('\n## ', start + 4);
    return text.slice(start + 1, next < 0 ? text.length : next).trim();
}

// A citation names a lesson (P1, AC 12) or the owner, and ends its line, as in "(stop-timing P1; ... in stage 0.)".
const citation = /\s+\((?:[^()]|\([^()]*\))*?(?:\bP\d+\b|\bAC \d+|Nigel)(?:[^()]|\([^()]*\))*?\)(?=\n|$)/g;

function withoutHistory(text) {
    return text
        .replace(citation, '')
        .replace(/^(## [^\n]+\n\n)Added for [\s\S]*?\n\n/, '$1');
}

function method(file) {
    return fs.readFileSync(path.join(root, 'method', file), 'utf8').replace(/\r\n/g, '\n');
}

function rules(part) {
    const readme = method('README.md');
    const version = (readme.match(/\*\*Version:\*\* `([^`]+)`/) || [])[1] || 'unknown';

    if (part === 'coding') {
        return method('coding-rules.md')
            .replace(/^# Coding rules/, `# The agentic factory method (${version}): coding rules`)
            .trim() + '\n';
    }

    if (part === 'ladder') {
        return [
            `# The agentic factory method (${version}): deciding without the owner`,
            '',
            withoutHistory(section(readme, 'Working unattended: decide, record, or park')),
            '',
        ].join('\n');
    }

    return [
        `# The agentic factory method (${version}), from the agentic-factory plugin`,
        '',
        'These rules hold in this session. The stage skills (/agentic-factory:research to review) say what each stage',
        'produces and what must be true before moving on.',
        '',
        'Without the Theseus tools (no mcp__theseus__ tools in this session):',
        '- record_decision: a dated row in the project file\'s Decisions table, by "<workstream> (default, for review)".',
        '- ask_owner, set_waiting (park): the question, options and your recommendation in work/<slug>/questions.md, and',
        '  "Waiting: owner: <what>" under the criterion it holds; carry on with what does not depend on it.',
        '- report_back: write work/<slug>/REPORT.md (/agentic-factory:report), then stop.',
        '- tick_criterion and the other project.md tools: edit by hand, in the shape method/project.md gives.',
        '- accept_spec: only the owner\'s explicit words accepting the spec count; quote them in a dated Decisions row.',
        '- a verifier card: /agentic-factory:verifier gives the command to start one in a fresh session.',
        '',
        withoutHistory(section(readme, 'Rules that hold everywhere')),
        '',
        withoutHistory(section(readme, 'Branches, worktrees and merging')),
        '',
        'The decide, record or park ladder and the coding rules are in this session too, from the plugin\'s other',
        'session-start hooks.',
        '',
    ].join('\n');
}

try {
    process.stdout.write(rules(process.argv[2]));
} catch (error) {
    process.stdout.write(`The agentic-factory plugin could not read its method files (${error.message}). `
        + 'Run /agentic-factory:check, and reinstall the plugin if files are missing.\n');
}
