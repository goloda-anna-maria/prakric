| # | File and line | Problem | Category | Fix |
|---|---|---|---|---|
| 1 | src/ExpenseTracker/Controllers/ExpensesController.cs | Не перевірено поведінку при Amount = 0 та Amount = -10 у всіх сценаріях запитів | Правильність | Додати явну перевірку Amount > 0 та повернути 400 Bad Request |
| 2 | src/ExpenseTracker/Controllers/ExpensesController.cs | Порожня категорія або категорія з пробілів може пройти часткову перевірку | Правильність | Перевіряти !string.IsNullOrWhiteSpace(Category) |
| 3 | src/ExpenseTracker/Controllers/ExpensesController.cs | Незрозумілі повідомлення про помилки для клієнта при невалідному вводі | Обробка помилок | Уніфікувати зрозуміле повідомлення про помилку |
| 4 | src/ExpenseTracker/Program.cs | Є незбережені локальні зміни поза окремим комітом рев'ю | Зайвий код | Перевірити git diff, прибрати зайве або винести в окремий коміт |
| 5 | src/ExpenseTracker/Controllers/ExpensesController.cs | Логіка перевірки полів Expense може дублюватися між створенням і оновленням | Зайвий код | Винести перевірку в окремий метод/клас під час рефакторингу |