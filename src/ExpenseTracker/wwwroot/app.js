const expenseForm = document.querySelector("#expense-form");
const expenseIdInput = document.querySelector("#expense-id");
const amountInput = document.querySelector("#amount");
const categoryInput = document.querySelector("#category");
const dateInput = document.querySelector("#date");
const commentInput = document.querySelector("#comment");
const suggestCategoryButton = document.querySelector("#suggest-category");
const categorySuggestionStatus = document.querySelector("#category-suggestion-status");
const expenseList = document.querySelector("#expense-list");
const notice = document.querySelector("#notice");
const submitButton = document.querySelector("#submit-button");
const cancelEditButton = document.querySelector("#cancel-edit");
const formTitle = document.querySelector("#form-title");
const connectionStatus = document.querySelector("#connection-status");
const connectionLabel = document.querySelector("#connection-label");
const ragForm = document.querySelector("#rag-form");
const ragQuestion = document.querySelector("#rag-question");
const ragSubmit = document.querySelector("#rag-submit");
const ragStatus = document.querySelector("#rag-status");
const ragResult = document.querySelector("#rag-result");
const ragAnswer = document.querySelector("#rag-answer");
const ragSourcesSection = document.querySelector("#rag-sources-section");
const ragSources = document.querySelector("#rag-sources");

const state = {
  expenses: [],
  aiSuggestedCategory: ""
};

const currencyFormatter = new Intl.NumberFormat("uk-UA", {
  style: "currency",
  currency: "UAH",
  maximumFractionDigits: 2
});

const dateFormatter = new Intl.DateTimeFormat("uk-UA", {
  day: "numeric",
  month: "short",
  year: "numeric"
});

function showNotice(message, type = "info") {
  notice.textContent = message;
  notice.className = `notice${type === "error" ? " is-error" : ""}${type === "success" ? " is-success" : ""}`;
  notice.hidden = !message;
}

function showCategorySuggestionStatus(message, type = "info") {
  categorySuggestionStatus.textContent = message;
  categorySuggestionStatus.className =
    `form-hint category-suggestion-status${type === "error" ? " is-error" : ""}${type === "success" ? " is-success" : ""}`;
  categorySuggestionStatus.hidden = !message;
}

function setConnectionStatus(connected) {
  connectionStatus.classList.toggle("is-online", connected);
  connectionStatus.classList.toggle("is-offline", !connected);
  connectionLabel.textContent = connected ? "З'єднання активне" : "База даних недоступна";
}

async function requestJson(url, options, isAiRequest = false) {
  const response = await fetch(url, options);
  if (!response.ok) {
    let message = `Помилка запиту (${response.status}).`;
    if (isAiRequest && response.status === 503) {
      throw new Error("AI-функція тимчасово недоступна, решта застосунку працює.");
    }
    if (isAiRequest && response.status === 429) {
      throw new Error("Забагато запитів, спробуйте за хвилину.");
    }

    const contentType = response.headers.get("content-type") || "";

    if (contentType.includes("application/json")) {
      const problem = await response.json();
      const validationMessages = problem.errors
        ? Object.values(problem.errors).flat()
        : [];
      message = validationMessages[0] || problem.detail || problem.error || problem.title || message;
    }

    throw new Error(message);
  }

  if (response.status === 204) {
    return null;
  }

  return response.json();
}

function sortExpenses(expenses) {
  return expenses.sort((first, second) =>
    second.date.localeCompare(first.date) || Number(second.id) - Number(first.id));
}

function formatDate(value) {
  const date = new Date(`${value}T00:00:00`);
  return Number.isNaN(date.getTime()) ? value : dateFormatter.format(date);
}

function updateSummary() {
  const total = state.expenses.reduce((sum, expense) => sum + Number(expense.amount), 0);
  const categories = new Set(
    state.expenses.map(expense => expense.category.trim().toLocaleLowerCase("uk-UA"))
  );

  document.querySelector("#total-amount").textContent = currencyFormatter.format(total);
  document.querySelector("#expense-count").textContent = state.expenses.length;
  document.querySelector("#category-count").textContent = categories.size;
}

function createCell(className, text) {
  const cell = document.createElement("td");
  if (className) {
    cell.className = className;
  }
  cell.textContent = text;
  return cell;
}

function createActionButton(label, action, isDelete = false) {
  const button = document.createElement("button");
  button.className = `row-action${isDelete ? " delete" : ""}`;
  button.type = "button";
  button.dataset.action = action;
  button.textContent = label;
  return button;
}

function renderExpenses() {
  expenseList.replaceChildren();
  updateSummary();

  if (state.expenses.length === 0) {
    const row = document.createElement("tr");
    const cell = createCell(
      "empty-state",
      "Поки немає витрат. Додайте перший запис у формі."
    );
    cell.colSpan = 4;
    row.append(cell);
    expenseList.append(row);
    return;
  }

  for (const expense of sortExpenses([...state.expenses])) {
    const row = document.createElement("tr");
    row.dataset.id = expense.id;

    const descriptionCell = document.createElement("td");
    const category = document.createElement("span");
    category.className = "expense-category";
    category.textContent = expense.category;
    const comment = document.createElement("span");
    comment.className = "expense-comment";
    comment.textContent = expense.comment || "Без коментаря";
    descriptionCell.append(category, comment);

    row.append(
      descriptionCell,
      createCell("", formatDate(expense.date)),
      createCell("expense-amount amount-column", currencyFormatter.format(Number(expense.amount)))
    );

    const actionsCell = document.createElement("td");
    const actions = document.createElement("div");
    actions.className = "row-actions";
    actions.append(
      createActionButton("Змінити", "edit"),
      createActionButton("Видалити", "delete", true)
    );
    actionsCell.append(actions);
    row.append(actionsCell);
    expenseList.append(row);
  }
}

async function loadExpenses() {
  try {
    const expenses = await requestJson("/api/expenses");
    state.expenses = Array.isArray(expenses) ? expenses : [];
    setConnectionStatus(true);
    showNotice("");
  } catch (error) {
    state.expenses = [];
    setConnectionStatus(false);
    showNotice(
      error.message ||
        "Не вдалося отримати витрати. Перевірте PostgreSQL і налаштування підключення в .env.",
      "error"
    );
  }

  renderExpenses();
}

function resetForm() {
  expenseForm.reset();
  expenseIdInput.value = "";
  dateInput.value = new Date().toISOString().slice(0, 10);
  formTitle.textContent = "Додати витрату";
  submitButton.textContent = "Зберегти витрату";
  cancelEditButton.hidden = true;
  state.aiSuggestedCategory = "";
  showCategorySuggestionStatus("");
}

commentInput.addEventListener("input", () => {
  if (state.aiSuggestedCategory &&
      categoryInput.value === state.aiSuggestedCategory) {
    categoryInput.value = "";
  }
  state.aiSuggestedCategory = "";
  showCategorySuggestionStatus("");
});

suggestCategoryButton.addEventListener("click", async () => {
  const comment = commentInput.value.trim();
  if (!comment) {
    showCategorySuggestionStatus("Спочатку додайте коментар до витрати.", "error");
    commentInput.focus();
    return;
  }

  suggestCategoryButton.disabled = true;
  showCategorySuggestionStatus("Підбираємо категорію…");

  try {
    const suggestion = await requestJson("/api/expenses/category-suggestion", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ comment })
    }, true);

    if (!suggestion.isAvailable) {
      showCategorySuggestionStatus(
        suggestion.error || suggestion.reason || "AI-підказка тимчасово недоступна.",
        "error"
      );
      return;
    }

    if (!suggestion.category) {
      showCategorySuggestionStatus(
        `${suggestion.reason} Вкажіть категорію вручну.`,
        "error"
      );
      return;
    }

    categoryInput.value = suggestion.category;
    state.aiSuggestedCategory = suggestion.category;
    showCategorySuggestionStatus(
      `Пропозиція: ${suggestion.category}. ${suggestion.reason} Перевірте або змініть її перед збереженням.`,
      "success"
    );
    categoryInput.focus();
  } catch (error) {
    showCategorySuggestionStatus(
      error.message || "Не вдалося отримати AI-підказку.",
      "error"
    );
  } finally {
    suggestCategoryButton.disabled = false;
  }
});

categoryInput.addEventListener("input", () => {
  state.aiSuggestedCategory = "";
  showCategorySuggestionStatus("");
});

expenseForm.addEventListener("submit", async event => {
  event.preventDefault();

  if (!expenseForm.reportValidity()) {
    return;
  }

  const id = expenseIdInput.value;
  const expense = {
    amount: Number(amountInput.value),
    category: categoryInput.value.trim(),
    date: dateInput.value,
    comment: commentInput.value.trim()
  };

  if (expense.amount <= 0 || !expense.category) {
    showNotice("Вкажіть суму більшу за нуль і заповніть категорію.", "error");
    return;
  }

  submitButton.disabled = true;
  try {
    await requestJson(id ? `/api/expenses/${id}` : "/api/expenses", {
      method: id ? "PUT" : "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(expense)
    });

    resetForm();
    showNotice(id ? "Зміни збережено." : "Витрату додано.", "success");
    await loadExpenses();
  } catch (error) {
    showNotice(error.message || "Не вдалося зберегти витрату.", "error");
  } finally {
    submitButton.disabled = false;
  }
});

cancelEditButton.addEventListener("click", () => {
  resetForm();
  showNotice("");
});

expenseList.addEventListener("click", async event => {
  const button = event.target.closest("button[data-action]");
  if (!button) {
    return;
  }

  const row = button.closest("tr[data-id]");
  const expense = state.expenses.find(item => String(item.id) === row.dataset.id);
  if (!expense) {
    return;
  }

  if (button.dataset.action === "edit") {
    expenseIdInput.value = expense.id;
    amountInput.value = expense.amount;
    categoryInput.value = expense.category;
    dateInput.value = expense.date;
    commentInput.value = expense.comment || "";
    formTitle.textContent = "Редагувати витрату";
    submitButton.textContent = "Зберегти зміни";
    cancelEditButton.hidden = false;
    showNotice("");
    amountInput.focus();
    return;
  }

  if (button.dataset.action === "delete" &&
      window.confirm(`Видалити витрату «${expense.category}»?`)) {
    button.disabled = true;
    try {
      await requestJson(`/api/expenses/${expense.id}`, { method: "DELETE" });
      showNotice("Витрату видалено.", "success");
      await loadExpenses();
    } catch (error) {
      showNotice(error.message || "Не вдалося видалити витрату.", "error");
      button.disabled = false;
    }
  }
});

ragForm.addEventListener("submit", async event => {
  event.preventDefault();
  const question = ragQuestion.value.trim();
  if (!question) {
    ragQuestion.focus();
    return;
  }

  ragSubmit.disabled = true;
  ragStatus.textContent = "Шукаємо у витратах…";
  ragResult.hidden = true;
  ragSources.replaceChildren();

  try {
    const result = await requestJson("/api/ai/ask", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ question })
    }, true);

    ragAnswer.textContent = result.answer;
    for (const source of result.sources || []) {
      const item = document.createElement("li");
      item.textContent = `${source.citation} Витрата #${source.expenseId}: ${source.content}`;
      ragSources.append(item);
    }
    ragSourcesSection.hidden = ragSources.childElementCount === 0;
    ragResult.hidden = false;
    ragStatus.textContent = "";
  } catch (error) {
    ragStatus.textContent = error.message || "Не вдалося отримати відповідь AI.";
  } finally {
    ragSubmit.disabled = false;
  }
});

resetForm();
loadExpenses();
