namespace PersonalLearning.Application.RetrievalItems;

public enum RetrievalItemGenerationValidationReason
{
    Unknown = 0,
    InvalidContractEnvelope,
    InvalidKnowledgeInput,
    ConceptEvidenceNotFound,
    ConnectionEvidenceNotFound,
    InputSizeLimitExceeded,
    RequestSizeLimitExceeded,
    EmptyItems,
    TooManyItems,
    InvalidExerciseType,
    InvalidConceptSelection,
    InvalidConnectionSelection,
    DuplicateItemKey,
    InvalidAuthoredContent,
    ItemEvidenceNotFound,
    MissingApplicationEvidence
}
