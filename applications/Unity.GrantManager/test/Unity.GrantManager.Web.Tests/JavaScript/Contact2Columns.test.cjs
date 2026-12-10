const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const path = require('node:path');
const { test } = require('node:test');
const vm = require('node:vm');

const webRoot = path.resolve(__dirname, '..', '..', '..', 'src', 'Unity.GrantManager.Web');
const expected = [
    ['contact2Name', 'Contact 2 Name', 'Alex Example'],
    ['contact2Title', 'Contact 2 Title', 'Director'],
    ['contact2Email', 'Contact 2 Email', 'alex@example.test'],
    ['contact2BusinessPhone', 'Contact 2 Business Phone', '555-0101'],
    ['contact2CellPhone', 'Contact 2 Cell Phone', '555-0102']
];

function assertContact2Columns(columns) {
    for (const [name, title, value] of expected) {
        const matches = columns.filter(column => column.name === name);
        assert.equal(matches.length, 1, name);
        const column = matches[0];
        assert.equal(column.title, title);
        assert.equal(column.data, name);
        assert.equal(column.render(value), value);
        assert.equal(column.render(null), '');
    }
}

function grantApplicationsOptions() {
    const source = readFileSync(path.join(webRoot, 'Pages', 'GrantApplications', 'Index.js'), 'utf8')
        .replace('    init();', '    initializeDataTableAndEvents(); return;');
    const $ = value => typeof value === 'function' ? value() : {};
    $.fn = { dataTable: { render: { text: () => ({ display: value => value }) } } };
    const context = {
        $,
        createNumberFormatter: () => ({}),
        getSelectColumn: () => ({ index: 0 }),
        initializeDataTable(options) {
            context.options = options;
            return { on() {} };
        },
        unity: { grantManager: { grantApplications: { grantApplication: { getList() {} } } } },
        abp: {
            localization: { getResource: () => key => key },
            auth: { isGranted: () => false }
        }
    };
    vm.runInNewContext(source, context);
    return context.options;
}

function applicantSubmissionsOptions() {
    const source = readFileSync(path.join(webRoot, 'Views', 'Shared', 'Components', 'ApplicantSubmissions', 'Default.js'), 'utf8');
    const captured = {};
    const stop = new Error('Options captured');
    const context = {
        $: value => typeof value === 'function' ? value() : { val: () => '' },
        createNumberFormatter: () => ({}),
        abp: { localization: { getResource: () => key => key } },
        initializeDataTable(options) {
            captured.options = options;
            throw stop;
        }
    };
    assert.throws(() => vm.runInNewContext(source, context), error => error === stop);
    return captured.options;
}

function applicantsOptions() {
    const source = readFileSync(path.join(webRoot, 'Pages', 'Applicants', 'Index.js'), 'utf8');
    const captured = {};
    const stop = new Error('Options captured');
    const $ = value => typeof value === 'function' ? value() : {};
    $.fn = { dataTable: { render: { text: () => ({ display: value => `escaped:${value}` }) } } };
    const context = {
        $,
        DataTable: { render: { date: () => () => '' } },
        getSelectColumn: () => ({}),
        abp: { localization: { currentCulture: { name: 'en' } } },
        unity: { grantManager: { applicants: { applicant: { getList() {} } } } },
        initializeDataTable(options) {
            captured.options = options;
            throw stop;
        }
    };
    assert.throws(() => vm.runInNewContext(source, context), error => error === stop);
    return captured.options;
}

test('Mapping screen restores Contact 2 name mappings with canonical precedence', () => {
    const source = readFileSync(path.join(webRoot, 'Pages', 'ApplicationForms', 'Mapping.js'), 'utf8');
    const bindExistingMaps = source.slice(source.indexOf('    function bindExistingMaps()'), source.indexOf('    function handleSync()'));
    for (const [mapping, expectedField] of [
        [{ Contact2Name: 's4_Contact1NameHidden' }, 's4_Contact1NameHidden'],
        [{ Contact2FullName: 'oldField' }, 'oldField'],
        [{ SigningAuthorityFullName: 'signingField' }, 'signingField'],
        [{ SigningAuthorityFullName: 'signingField', Contact2FullName: 'oldField' }, 'oldField'],
        [{ Contact2FullName: 'oldField', Contact2Name: 's4_Contact1NameHidden' }, 's4_Contact1NameHidden']
    ]) {
        const card = {};
        const mapped = [];
        const errors = [];
        const fields = Object.fromEntries(['s4_Contact1NameHidden', 'oldField', 'signingField']
            .map(field => [field, { appendChild: value => mapped.push([field, value]) }]));
        const context = {
            existingMappingString: JSON.stringify(mapping),
            document: { getElementById: id => id === 'unity_Contact2Name' ? card : fields[id] },
            abp: { notify: { error: (...args) => errors.push(args) } },
            console
        };
        vm.runInNewContext(`${bindExistingMaps}\nbindExistingMaps();`, context);
        assert.deepEqual(mapped, [[expectedField, card]]);
        assert.deepEqual(errors, []);
    }
});

test('Email renderers resolve current and legacy contact name tokens', () => {
    const widgetSource = readFileSync(path.join(webRoot, 'Views', 'Shared', 'Components', 'EmailsWidget', 'Default.js'), 'utf8');
    const widgetFunction = widgetSource.slice(widgetSource.indexOf('    function extractTemplateData('), widgetSource.indexOf('    function buildConfirmationMessage()'));
    const bulkSource = readFileSync(path.join(webRoot, 'Pages', 'BulkEmailNotifications', 'ComposeAndSendEmailModal.js'), 'utf8');
    const bulkStart = bulkSource.indexOf('    function processTemplateValue(');
    const bulkEnd = bulkSource.indexOf('\n    function ', bulkStart + 1);
    const bulkFunction = bulkSource.slice(bulkStart, bulkEnd);
    for (const [token, mapTo, expected] of [
        ['contact_name', 'contactName', 'Contact One'],
        ['contact_full_name', 'contactName', 'Contact One'],
        ['contact2_name', 'contact2Name', 'Contact Two'],
        ['contact2_full_name', 'contact2Name', 'Contact Two'],
        ['contact2_full_name', 'contact2FullName', 'Contact Two'],
        ['contact2_full_name', 'signingAuthorityFullName', 'Contact Two']
    ]) {
        const mapping = { token, mapTo };
        const details = { contactName: 'Contact One', contact2Name: 'Contact Two' };
        const context = {
            templateVariablesByToken: new Map([[mapping.token, mapping]]),
            templateTokenPattern: /\{\{(\w+)\}\}/g,
            getValueByPath: (obj, path) => obj[path],
            readValueByPath: (obj, path) => obj[path],
            processString: (_token, value) => value,
            formatTemplateValue: (_token, value) => value
        };
        vm.runInNewContext(`${widgetFunction}\n${bulkFunction}`, context);
        assert.equal(context.extractTemplateData(details, [mapping])[token], expected);
        assert.equal(context.processTemplateValue(`{{${token}}}`, details, false), expected);
    }
});

test('Email variable menus offer only the current contact name tokens', async () => {
    const mappings = [
        { token: 'contact_name', name: 'Contact Name', mapTo: 'contactName' },
        { token: 'contact_full_name', name: 'Contact Name', mapTo: 'contactName' },
        { token: 'contact2_name', name: 'Contact 2 Name', mapTo: 'contact2Name' },
        { token: 'contact2_full_name', name: 'Contact 2 Name', mapTo: 'contact2Name' },
        { token: 'contact2_title', name: 'Contact 2 Title', mapTo: 'contact2Title' }
    ];
    const bulkSource = readFileSync(path.join(webRoot, 'Pages', 'BulkEmailNotifications', 'ComposeAndSendEmailModal.js'), 'utf8');
    const bulkStart = bulkSource.indexOf('    function buildComposeVariableMenuItems(');
    const bulkEnd = bulkSource.indexOf('\n    async function ', bulkStart);
    const widgetSource = readFileSync(path.join(webRoot, 'Views', 'Shared', 'Components', 'EmailsWidget', 'Default.js'), 'utf8');
    const widgetStart = widgetSource.indexOf('function buildVariablesMenuItems(');
    const widgetEnd = widgetSource.indexOf('\n/**', widgetStart);
    const settingsSource = readFileSync(path.resolve(webRoot, '..', '..', 'modules', 'Unity.Notifications', 'src',
        'Unity.Notifications.Web', 'Views', 'Settings', 'NotificationsSettingGroup', 'Default.js'), 'utf8');
    const settingsStart = settingsSource.indexOf('    function initializeTemplateEditor(');
    const settingsEnd = settingsSource.indexOf("\n    $('#templateType').on(", settingsStart);
    const context = {
        templateVariables: mappings,
        templateVariableRequestVersion: 0,
        editorInitializationPromise: Promise.resolve(),
        dropdownItems: [],
        $: () => ({ val() {} }),
        fetchTemplateVariables: () => ({
            done(callback) { callback(mappings); return this; },
            fail() { return this; }
        }),
        initializeEditor(_data, items) { context.settingsItems = items; }
    };
    vm.runInNewContext(
        `${bulkSource.slice(bulkStart, bulkEnd)}\n${widgetSource.slice(widgetStart, widgetEnd)}\n${settingsSource.slice(settingsStart, settingsEnd)}`,
        context);
    const inserted = [];
    const editor = { insertContent: value => inserted.push(value) };
    for (const menu of [context.buildComposeVariableMenuItems(editor), context.buildVariablesMenuItems(mappings, editor)]) {
        assert.deepEqual(Array.from(menu, item => item.text), ['Contact Name', 'Contact 2 Name', 'Contact 2 Title']);
        menu.forEach(item => item.onAction());
    }
    assert.deepEqual(inserted, [
        '{{contact_name}}', '{{contact2_name}}', '{{contact2_title}}',
        '{{contact_name}}', '{{contact2_name}}', '{{contact2_title}}'
    ]);
    context.initializeTemplateEditor({});
    await context.editorInitializationPromise;
    assert.deepEqual(Array.from(context.settingsItems, item => item.value), ['contact_name', 'contact2_name', 'contact2_title']);
});

test('Grant Applications column options display Contact 2 fields', () => {
    assertContact2Columns(grantApplicationsOptions().listColumns);
});

test('Grant Applications offers contact type columns that refresh their data', () => {
    const columns = grantApplicationsOptions().listColumns;
    for (const [name, title] of [['contactType', 'Contact Type'], ['contact2Type', 'Contact 2 Type']]) {
        const matches = columns.filter(column => column.name === name);
        assert.equal(matches.length, 1);
        const column = matches[0];
        assert.equal(column.title, title);
        assert.equal(column.data, name);
        assert.equal(column.refreshData, true);
        assert.equal(column.render('Financial Officer'), 'Financial Officer');
        assert.equal(column.render(null), '');
    }
});

test('Applicants offers contact type and primary columns', () => {
    const options = applicantsOptions();
    const type = options.listColumns.find(column => column.name === 'contactType');
    const primary = options.listColumns.find(column => column.name === 'contactIsPrimary');
    assert.equal(type.title, 'Contact Type');
    assert.equal(type.data, 'contactType');
    assert.equal(type.render('Primary Contact', 'display'), 'escaped:Primary Contact');
    assert.equal(type.render('Primary Contact', 'filter'), 'Primary Contact');
    assert.equal(primary.title, 'Is Primary');
    assert.equal(primary.data, 'contactIsPrimary');
    assert.equal(primary.render(true), 'Yes');
    assert.equal(primary.render(false), 'No');
    assert.equal(primary.render(null), '');
    assert.equal(options.defaultVisibleColumns.includes(type.name), false);
    assert.equal(options.defaultVisibleColumns.includes(primary.name), false);
});

test('Applicant submissions column options display Contact 2 fields', () => {
    assertContact2Columns(applicantSubmissionsOptions().listColumns);
});

function loadSavedColumnState(options, savedColumns, order = [], liveColumns = expected.map(([name]) => ({ name, bVisible: false }))) {
    const source = readFileSync(path.resolve(webRoot, '..', '..', 'modules', 'Unity.Theme.UX2', 'src',
        'Unity.Theme.UX2', 'wwwroot', 'themes', 'ux2', 'table-utils.js'), 'utf8');
    const $ = () => ({ click() {}, keydown() {}, val() {}, length: 0 });
    $.fn = {};
    let configuration;
    const context = {
        $, document: {},
        abp: { libs: { datatables: { createAjax: () => ({}) } } },
        DataTable: function (_dt, config) {
            configuration = config;
            return { on() {} };
        }
    };
    vm.runInNewContext(source, context);
    context.assignColumnIndices = columns => columns;
    context.getVisibleColumnIndexes = () => [];
    context.getDefaultSortOrder = () => [];
    context.prepareActionButtons = () => [];
    context.addDataTableFixCSS = () => {};
    context.buildColumnDefs = () => [];
    context.initializeFilterRowPlugin = () => {};
    context.moveButtonsToContainer = () => {};
    context.init = () => {};
    context.setupExternalSearch = () => {};
    context.initializeDataTable({
        dt: { closest: () => ({ addClass() {} }) },
        listColumns: options.listColumns,
        savedColumnNameAliases: options.savedColumnNameAliases,
        persistSearchState: options.persistSearchState
    });
    const state = { columns: savedColumns, order };
    configuration.stateLoadParams({
        aoColumns: liveColumns,
        oInit: {}
    }, state);
    return state;
}

test('Applicants keeps existing saved columns when contact columns are added', () => {
    const options = applicantsOptions();
    const state = loadSavedColumnState(options, [
        { name: 'applicantName', visible: true, search: { search: 'example' } }
    ], [[1, 'asc']], [
        { name: 'applicantName', bVisible: true },
        { name: 'contactType', bVisible: false },
        { name: 'contactIsPrimary', bVisible: false }
    ]);
    assert.equal(state.columns[0].visible, true);
    assert.equal(state.columns[0].search.search, 'example');
    assert.equal(state.columns[1].visible, false);
    assert.equal(state.columns[2].visible, false);
    assert.equal(state.order[0][0], 1);
});

for (const [label, getOptions] of [
    ['Grant Applications', grantApplicationsOptions],
    ['Applicant submissions', applicantSubmissionsOptions]
]) {
    test(`${label} restores Signing Authority saved column visibility and order`, () => {
        const saved = expected.map(([name]) => ({
            name: name === 'contact2Name' ? 'signingAuthorityFullName' : name.replace('contact2', 'signingAuthority'),
            visible: true,
            search: { search: 'previous filter' }
        }));
        const options = getOptions();
        const state = loadSavedColumnState(options, saved, [
            ['signingAuthorityEmail', 'asc'], [2, 'desc']
        ]);
        const columns = state.columns;
        for (const [index, [name]] of expected.entries()) {
            assert.equal(columns[index].name, name);
            assert.equal(columns[index].visible, true);
            assert.equal(columns[index].search.search, options.persistSearchState === false ? '' : 'previous filter');
        }
        assert.equal(state.order[0][0], 'contact2Email');
        assert.equal(state.order[0][1], 'asc');
        assert.equal(state.order[1][0], 2);
    });

    test(`${label} restores Contact 2 Full Name saved state`, () => {
        const state = loadSavedColumnState(getOptions(), [
            { name: 'signingAuthorityFullName', visible: false },
            { name: 'contact2FullName', visible: true }
        ], [['contact2FullName', 'asc']]);
        assert.equal(state.columns.find(column => column.name === 'contact2Name').visible, true);
        assert.equal(state.order[0][0], 'contact2Name');
    });
}

test('Current Contact 2 saved state takes precedence over its legacy alias', () => {
    const { columns } = loadSavedColumnState(grantApplicationsOptions(), [
        { name: 'signingAuthorityEmail', visible: true },
        { name: 'contact2Email', visible: false }
    ]);
    assert.equal(columns.find(column => column.name === 'contact2Email').visible, false);
});
