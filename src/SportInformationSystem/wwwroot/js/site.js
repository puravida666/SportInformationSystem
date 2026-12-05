document.querySelectorAll("[data-confirm]").forEach((button) => {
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
const team = document.querySelector("#TeamId");
const teamHelp = document.querySelector("#team-help");
const level = document.querySelector("#International");
if (athlete && discipline && competition && team && teamHelp && level) {
    const filterTeams = () => {
        const national = competition.value === "0" ? level.value
            : competition.selectedOptions[0].dataset.international;
        const membership = athlete.selectedOptions[0]?.dataset.teams?.split(",") ?? [];
        const sport = discipline.selectedOptions[0]?.dataset.sport;
        let available = 0;
        for (const option of Array.from(team.options).slice(1)) {
            const matches = membership.includes(option.value) && option.dataset.national === national
                && option.dataset.sports.split(",").includes(sport);
            option.hidden = !matches;
            option.disabled = !matches;
            if (matches) available++;
        }
        if (team.selectedOptions[0]?.disabled) team.value = "";
        teamHelp.textContent = !athlete.value || !sport
            ? "Сначала выберите спортсмена и дисциплину."
            : national === "true"
                ? (available ? "Международный старт — сборная." : "У спортсмена нет подходящей сборной среди ваших команд.")
                : (available ? "Внутренний старт — клуб." : "У спортсмена нет подходящего клуба среди ваших команд.");
    };
    [athlete, discipline, competition, level].forEach(input => input.addEventListener("change", filterTeams));
    filterTeams();
}
