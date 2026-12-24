// Подтверждение действий и обновление формы результата в браузере.
document.querySelectorAll("[data-confirm]").forEach((button) => {
    // Отменяет действие кнопки, если пользователь отклонил подтверждение.
    button.addEventListener("click", (event) => {
        if (!window.confirm(button.dataset.confirm)) event.preventDefault();
    });
});

const discipline = document.querySelector("#DisciplineId");
const details = document.querySelector("#discipline-details");
const numberResult = document.querySelector("#number-result");
const numberInput = document.querySelector("#Value");
const durationResult = document.querySelector("#duration-result");
if (discipline && details && numberResult && numberInput && durationResult) {
    // Переключает ввод между числом и временем и показывает правило сравнения.
    const showDiscipline = () => {
        const option = discipline.selectedOptions[0];
        const isDuration = option?.dataset.duration === "true";
        numberResult.hidden = isDuration;
        numberInput.disabled = isDuration;
        durationResult.hidden = !isDuration;
        durationResult.disabled = !isDuration;
        details.textContent = option?.dataset.unit
            ? `Единица измерения: ${option.dataset.unit}. Сравнение: ${option.dataset.direction}.`
            : "";
    };
    discipline.addEventListener("change", showDiscipline);
    showDiscipline();
}

const competition = document.querySelector("#CompetitionId");
const newCompetition = document.querySelector("#new-competition");
if (competition && newCompetition) {
    // Показывает поля нового соревнования и меняет их обязательность.
    const showCompetition = () => {
        const existing = competition.value !== "0";
        newCompetition.hidden = existing;
        newCompetition.disabled = existing;
        newCompetition.querySelectorAll("input").forEach((input) => { input.required = !existing; });
    };
    competition.addEventListener("change", showCompetition);
    showCompetition();
}

const athlete = document.querySelector("#AthleteId");
const athleteHelp = document.querySelector("#athlete-help");
const team = document.querySelector("#TeamId");
const teamHelp = document.querySelector("#team-help");
const level = document.querySelector("#International");
const category = document.querySelector("#Category");
if (athlete && athleteHelp && discipline && competition && team && teamHelp && level && category) {
    const teamOptions = Array.from(team.options).slice(1);
    const athleteOptions = Array.from(athlete.options).slice(1);

    // Согласует списки команд и спортсменов с видом спорта, уровнем старта и зачётом.
    const filterParticipants = () => {
        const national = competition.value === "0" ? level.value
            : competition.selectedOptions[0].dataset.international;
        const sport = discipline.selectedOptions[0]?.dataset.sport;
        const eligibleTeams = new Set(teamOptions
            .filter(option => option.dataset.national === national
                && option.dataset.sports.split(",").includes(sport))
            .map(option => option.value));

        let activeAthletes = 0;
        for (const option of athleteOptions) {
            const matches = option.dataset.category === category.value
                && option.dataset.teams.split(",").some(id => eligibleTeams.has(id));
            option.hidden = !matches;
            option.disabled = !matches;
            if (matches) activeAthletes++;
        }
        if (athlete.selectedOptions[0]?.disabled) athlete.value = "";

        const membership = athlete.selectedOptions[0]?.dataset.teams?.split(",") ?? [];
        for (const option of teamOptions) {
            const matches = eligibleTeams.has(option.value) && membership.includes(option.value);
            option.hidden = !matches;
            option.disabled = !matches;
        }
        if (team.selectedOptions[0]?.disabled) team.value = "";

        athleteHelp.textContent = !sport || !category.value ? "Сначала выберите дисциплину и зачёт."
            : activeAthletes ? "" : "В подходящих командах пока нет спортсменов этой категории.";
        teamHelp.textContent = !athlete.value ? "Сначала выберите спортсмена."
            : national === "true" ? "Международный старт — сборная." : "Внутренний старт — российский клуб.";
    };
    // При изменении любого из этих полей заново проверяем состав участников.
    [athlete, discipline, competition, level, category].forEach(input => input.addEventListener("change", filterParticipants));
    filterParticipants();
}
