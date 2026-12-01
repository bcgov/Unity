const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const path = require('node:path');
const { test } = require('node:test');
const vm = require('node:vm');

const source = readFileSync(path.resolve(__dirname,
    '../../../src/Unity.GrantManager.Web/Views/Shared/Components/ApplicantInfo/Default.js'), 'utf8');

test('Contact2Info partial updates use the Contact2 API field names', () => {
    const $ = () => ({ on() {} });
    const context = vm.createContext({ $, abp: { widgets: {} }, document: {} });
    vm.runInContext(source, context);

    const widget = context.abp.widgets.ApplicantInfo({ data: () => null });
    widget.zoneForm = {
        modifiedFields: new Set(['Contact2Info.Email', 'Contact2Info.Role', 'ApplicantSummary.OrgName'])
    };
    widget.serializeWidget = () => ({
        'Contact2Info.Email': '',
        'Contact2Info.Role': 'Executive',
        'Contact2Info.Name': 'Unchanged',
        'ApplicantSummary.OrgName': 'Example'
    });

    const result = JSON.parse(JSON.stringify(widget.getPartialUpdate()));
    assert.deepEqual(result, {
        modifiedFields: ['Contact2.Email', 'Contact2.Role', 'ApplicantSummary.OrgName'],
        data: {
            Contact2: { Email: '', Role: 'Executive' },
            ApplicantSummary: { OrgName: 'Example' }
        }
    });
});
