document.querySelectorAll("[data-confirm]").forEach((button) => {
    button.addEventListener("click", (event) => {
        if (!window.confirm(button.dataset.confirm)) event.preventDefault();
    });
});

const discipline = document.querySelector("#DisciplineId");
const details = document.querySelector("#discipline-details");
if (discipline && details) {
    const showDiscipline = () => {
        const option = discipline.selectedOptions[0];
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
