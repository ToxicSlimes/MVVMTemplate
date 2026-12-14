using Core.Abstractions.Results;

namespace Core.Abstractions.Services.Save
{
    public readonly struct RawSaveCopies
    {
        private RawSaveCopies(bool isRejectedSlot)
            : this(default, default, false)
        {
            IsRejectedSlot = isRejectedSlot;
        }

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
            IsRejectedSlot = false;
        }

        public static RawSaveCopies RejectedSlot => new(true);
        public OperationResult<byte[]> Primary { get; }
        public OperationResult<byte[]> Backup { get; }
        public bool AreBothMissing { get; }
        public bool IsRejectedSlot { get; }
    }
}
