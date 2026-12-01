const uploadForm = document.getElementById('upload-form');
const reportForm = document.getElementById('report-form');
const summaryForm = document.getElementById('summary-form');
const reportPanel = document.getElementById('report');
const summaryPanel = document.getElementById('summary');
const uploadStatus = document.getElementById('upload-status');
let submissionKey = crypto.randomUUID();

uploadForm.addEventListener('submit', upload);
uploadForm.addEventListener('change', resetKey);
reportForm.addEventListener('submit', openReport);
summaryForm.addEventListener('submit', openSummary);

function resetKey() { submissionKey = crypto.randomUUID(); }

function element(tag, text, className) {
    const node = document.createElement(tag);
    if (text !== undefined) node.textContent = text;
    if (className) node.className = className;
    return node;
}

async function request(path, options) {
    const response = await fetch(path, options);
    const body = await response.json();
    if (!response.ok) {
        let message = body.message || 'Ошибка запроса: ' + response.status;
        if (body.submissionId) message += ' Id сдачи: ' + body.submissionId;
        throw new Error(message);
    }
    return body;
}

async function upload(event) {
    event.preventDefault();
    const button = uploadForm.querySelector('button');
    const form = new FormData(uploadForm);
    const key = submissionKey;
    button.disabled = true;
    uploadStatus.className = '';
    uploadStatus.textContent = 'Сохраняем и проверяем... Id: ' + key;
    reportForm.elements.id.value = key;
    try {
        const submission = await request('/submissions', {
            method: 'POST', headers: { 'Idempotency-Key': key }, body: form
        });
        renderReport(submission);
        uploadStatus.textContent = 'Проверка завершена. Повторная отправка этих же данных не создаст дубликат.';
        summaryForm.elements.assignment.value = submission.assignment;
        await loadSummary(submission.assignment);
    } catch (error) {
        uploadStatus.className = 'error';
        uploadStatus.textContent = error.message + ' Повторите отправку, сохранив те же данные. Id: ' + key;
    } finally { button.disabled = false; }
}

async function openReport(event) {
    event.preventDefault();
    await loadReport(reportForm.elements.id.value.trim());
}

async function loadReport(id) {
    reportPanel.replaceChildren(element('p', 'Загружаем отчёт...'));
    try {
        const submission = await request('/submissions/' + encodeURIComponent(id));
        renderReport(submission);
    } catch (error) { reportPanel.replaceChildren(element('p', error.message, 'error')); }
}

function renderReport(submission) {
    reportForm.elements.id.value = submission.id;
    reportPanel.replaceChildren(element('span', submission.status, 'badge ' + submission.status));
    reportPanel.append(element('p', submission.student + ' / ' + submission.assignment));
    reportPanel.append(element('p', 'Id: ' + submission.id, 'facts'));
    if (!submission.report) {
        reportPanel.append(element('p', 'Сдача зарегистрирована, но отчёт ещё не получен. Если файл не сохранился, отправьте его повторно с теми же данными и Id.'));
        const retry = element('button', 'Повторить анализ сохранённого файла');
        retry.dataset.id = submission.id;
        retry.addEventListener('click', retryAnalysis);
        reportPanel.append(retry);
        return;
    }
    reportPanel.append(element('p', submission.report.ruleVersion + ' · ' + new Date(submission.report.checkedAt).toLocaleString('ru-RU'), 'facts'));
    const checks = element('ul', undefined, 'checks');
    for (const check of submission.report.checks) {
        checks.append(element('li', (check.passed ? '✓ ' : '✕ ') + check.message));
    }
    reportPanel.append(checks);
    const download = element('a', 'Скачать исходный архив');
    download.href = '/artifacts/' + encodeURIComponent(submission.id) + '/content';
    reportPanel.append(download);
}

async function retryAnalysis(event) {
    const button = event.currentTarget;
    button.disabled = true;
    try {
        renderReport(await request('/submissions/' + button.dataset.id + '/analysis', { method: 'POST' }));
    } catch (error) { reportPanel.append(element('p', error.message, 'error')); }
    finally { button.disabled = false; }
}

async function openSummary(event) {
    event.preventDefault();
    await loadSummary(summaryForm.elements.assignment.value.trim());
}

async function loadSummary(assignment) {
    summaryPanel.replaceChildren(element('p', 'Загружаем сводку...'));
    try {
        const summary = await request('/assignments/' + encodeURIComponent(assignment) + '/reports');
        summaryPanel.replaceChildren(element('p', 'Всего: ' + summary.total + ' · Passed: ' + summary.passed + ' · Failed: ' + summary.failed + ' · Pending: ' + summary.pending));
        const table = element('table');
        const head = element('tr');
        for (const title of ['Студент', 'Файл', 'Статус', 'Время']) head.append(element('th', title));
        const thead = element('thead');
        thead.append(head);
        table.append(thead);
        const tbody = element('tbody');
        for (const submission of summary.submissions) {
            const row = element('tr');
            const name = element('td');
            const link = element('button', submission.student, 'link');
            link.dataset.id = submission.id;
            link.addEventListener('click', selectSubmission);
            name.append(link);
            row.append(name, element('td', submission.fileName));
            const status = element('td');
            status.append(element('span', submission.status, 'badge ' + submission.status));
            row.append(status, element('td', new Date(submission.submittedAt).toLocaleString('ru-RU')));
            tbody.append(row);
        }
        table.append(tbody);
        const wrapper = element('div', undefined, 'table-wrap');
        wrapper.append(table);
        summaryPanel.append(wrapper);
    } catch (error) { summaryPanel.replaceChildren(element('p', error.message, 'error')); }
}

async function selectSubmission(event) {
    await loadReport(event.currentTarget.dataset.id);
    reportPanel.scrollIntoView({ behavior: 'smooth', block: 'center' });
}
