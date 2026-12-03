using Core.Abstractions.Results;

namespace Core.Abstractions.Services.Save
{
    public readonly struct RawSaveCopies
    {
        public RawSaveCopies(
            OperationResult<byte[]> primary,
            OperationResult<byte[]> backup)
            : this(primary, backup, false)
        {
        }

        public RawSaveCopies(
            OperationResult<byte[]> primary,
            OperationResult<byte[]> backup,
            bool areBothMissing)
        {
            Primary = primary;
            Backup = backup;
            AreBothMissing = areBothMissing;
        }

        public OperationResult<byte[]> Primary { get; }
        public OperationResult<byte[]> Backup { get; }
        public bool AreBothMissing { get; }
    }
}
