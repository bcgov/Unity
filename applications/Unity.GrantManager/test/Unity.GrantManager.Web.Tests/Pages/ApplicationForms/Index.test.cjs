const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const path = require('node:path');
const { test } = require('node:test');
const vm = require('node:vm');

const script = readFileSync(path.resolve(__dirname, '../../../../src/Unity.GrantManager.Web/Pages/ApplicationForms/Index.js'), 'utf8');

function initialize({ granted = true, confirmed = true, deletionFails = false } = {}) {
    const calls = { deletes: [], notifications: [], reloads: 0, permissions: [] };
    let configuration;
    const table = { ajax: { reload() { calls.reloads++; } } };
    const $ = argument => typeof argument === 'function' ? argument() : {};
    $.fn = { dataTable: { Buttons: { defaults: { dom: { button: {} } } } } };
    const context = {
        $,
        abp: {
            appPath: '/',
            localization: { getResource: () => (key, ...args) => [key, ...args].join(':') },
            auth: { isGranted(permission) { calls.permissions.push(permission); return granted; } },
            ModalManager: function () { this.onResult = () => {}; this.onOpen = () => {}; },
            message: { confirm: async () => confirmed },
            notify: { success(message) { calls.notifications.push(message); } }
        },
        unity: { grantManager: { applicationForms: { applicationForm: {
            getList() {},
            delete(id) {
                calls.deletes.push(id);
                return deletionFails ? Promise.reject(new Error('Deletion failed')) : Promise.resolve();
            }
        } } } },
        commonTableActionButtons: () => [],
        initializeDataTable(config) { configuration = config; return table; }
    };
    vm.runInNewContext(script, context);
    const action = configuration.listColumns[0].rowAction.items.find(item => item.text === 'ApplicationForms:DeleteForm');
    return { action, calls };
}

test('Delete Form visibility uses the Delete Forms permission', () => {
    const { action, calls } = initialize({ granted: false });
    assert.equal(action.visible, false);
    assert.deepEqual(calls.permissions, ['GrantManagerManagement.ApplicationForms.Delete']);
});

test('cancelling deletion keeps the row and makes no request', async () => {
    const { action, calls } = initialize({ confirmed: false });
    await action.action({ record: { id: 'form-id', applicationFormName: 'Existing form' } });
    assert.deepEqual(calls.deletes, []);
    assert.equal(calls.reloads, 0);
});

test('confirmed deletion refreshes the list and shows success', async () => {
    const { action, calls } = initialize();
    await action.action({ record: { id: 'form-id', applicationFormName: 'Existing form' } });
    assert.deepEqual(calls.deletes, ['form-id']);
    assert.equal(calls.reloads, 1);
    assert.deepEqual(calls.notifications, ['ApplicationForms:DeletedSuccessfully']);
});

test('a failed deletion keeps the row and does not show success', async () => {
    const { action, calls } = initialize({ deletionFails: true });
    await assert.rejects(
        action.action({ record: { id: 'form-id', applicationFormName: 'Existing form' } }),
        /Deletion failed/
    );
    assert.equal(calls.reloads, 0);
    assert.deepEqual(calls.notifications, []);
});

function initializeCreate({ registration = {}, confirmed = true } = {}) {
    const calls = { lookups: [], restores: [], submits: 0, warnings: [], notifications: [], closed: 0, reloads: 0 };
    let ajaxOptions;
    const $form = {
        abpAjaxForm(options) { ajaxOptions = options; },
        valid: () => true,
        find: () => ({ val: () => ' chefs-id ' }),
        submit() { calls.submits++; ajaxOptions.beforeSubmit(); }
    };
    const modals = [];
    const $ = argument => typeof argument === 'function' ? argument() : {};
    $.fn = { dataTable: { Buttons: { defaults: { dom: { button: {} } } } } };
    const context = {
        $,
        abp: {
            appPath: '/',
            localization: { getResource: () => (key, ...args) => [key, ...args].join(':') },
            auth: { isGranted: () => true },
            ModalManager: function () {
                const modal = this;
                modals.push(modal);
                this.onResult = () => {};
                this.onOpen = callback => { modal.openCallback = callback; };
                this.getForm = () => $form;
                this.close = () => { calls.closed++; };
            },
            message: { confirm: async () => confirmed, warn(message) { calls.warnings.push(message); } },
            notify: { success(message) { calls.notifications.push(message); } }
        },
        unity: { grantManager: { applicationForms: { applicationForm: {
            getList() {},
            async getChefsFormRegistration(id) { calls.lookups.push(id); return registration; },
            async restore(id) { calls.restores.push(id); }
        } } } },
        commonTableActionButtons: () => [],
        initializeDataTable() { return { ajax: { reload() { calls.reloads++; } } }; }
    };
    vm.runInNewContext(script, context);
    modals[0].openCallback();
    const submit = async () => {
        const result = ajaxOptions.beforeSubmit();
        await new Promise(resolve => setImmediate(resolve));
        return result;
    };
    return { submit, calls };
}

test('creating with an unused CHEFS Form ID submits the form after the check', async () => {
    const { submit, calls } = initializeCreate({ registration: { applicationFormId: null } });
    assert.equal(await submit(), false);
    assert.deepEqual(calls.lookups, ['chefs-id']);
    assert.equal(calls.submits, 1);
});

test('creating with the CHEFS Form ID of a visible form warns and does not submit', async () => {
    const { submit, calls } = initializeCreate({
        registration: { applicationFormId: 'form-id', applicationFormName: 'Existing', isDeleted: false }
    });
    await submit();
    assert.equal(calls.submits, 0);
    assert.deepEqual(calls.warnings, ['ApplicationForms:ChefsFormIdAlreadyExists:Existing']);
});

test('creating with the CHEFS Form ID of a deleted form restores it when confirmed', async () => {
    const { submit, calls } = initializeCreate({
        registration: { applicationFormId: 'form-id', applicationFormName: 'Deleted', isDeleted: true }
    });
    await submit();
    assert.equal(calls.submits, 0);
    assert.deepEqual(calls.restores, ['form-id']);
    assert.equal(calls.closed, 1);
    assert.equal(calls.reloads, 1);
    assert.deepEqual(calls.notifications, ['ApplicationForms:RestoredSuccessfully']);
});

test('declining the restore of a deleted form creates nothing', async () => {
    const { submit, calls } = initializeCreate({
        registration: { applicationFormId: 'form-id', applicationFormName: 'Deleted', isDeleted: true },
        confirmed: false
    });
    await submit();
    assert.equal(calls.submits, 0);
    assert.deepEqual(calls.restores, []);
    assert.equal(calls.closed, 0);
});
