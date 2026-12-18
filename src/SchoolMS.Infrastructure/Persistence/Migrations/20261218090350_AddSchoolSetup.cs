using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolMS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218090350_AddSchoolSetup : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "academic_sessions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                start_date = table.Column<DateOnly>(type: "date", nullable: false),
                end_date = table.Column<DateOnly>(type: "date", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_academic_sessions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "classes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_classes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "staff",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                employee_no = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                full_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                father_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                cnic = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                mobile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                designation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                qualification = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                join_date = table.Column<DateOnly>(type: "date", nullable: false),
                basic_salary = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                is_teacher = table.Column<bool>(type: "boolean", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "subjects",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_subjects", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "sections",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                class_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                capacity = table.Column<int>(type: "integer", nullable: false),
                class_teacher_id = table.Column<Guid>(type: "uuid", nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_sections_classes_class_id",
                    column: x => x.class_id,
                    principalTable: "classes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_sections_staff_class_teacher_id",
                    column: x => x.class_teacher_id,
                    principalTable: "staff",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "class_subjects",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                class_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_class_subjects", x => x.id);
                table.ForeignKey(
                    name: "fk_class_subjects_classes_class_id",
                    column: x => x.class_id,
                    principalTable: "classes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_class_subjects_subjects_subject_id",
                    column: x => x.subject_id,
                    principalTable: "subjects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "teacher_assignments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                section_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_teacher_assignments", x => x.id);
                table.ForeignKey(
                    name: "fk_teacher_assignments_academic_sessions_session_id",
                    column: x => x.session_id,
                    principalTable: "academic_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_teacher_assignments_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_teacher_assignments_staff_staff_id",
                    column: x => x.staff_id,
                    principalTable: "staff",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_teacher_assignments_subjects_subject_id",
                    column: x => x.subject_id,
                    principalTable: "subjects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_academic_sessions_school_id_name",
            table: "academic_sessions",
            columns: new[] { "school_id", "name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ux_academic_sessions_one_active",
            table: "academic_sessions",
            column: "school_id",
            unique: true,
            filter: "is_active = true AND is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_class_subjects_class_id_subject_id",
            table: "class_subjects",
            columns: new[] { "class_id", "subject_id" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_class_subjects_school_id",
            table: "class_subjects",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_class_subjects_subject_id",
            table: "class_subjects",
            column: "subject_id");

        migrationBuilder.CreateIndex(
            name: "ix_classes_school_id",
            table: "classes",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_classes_school_id_name",
            table: "classes",
            columns: new[] { "school_id", "name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_sections_class_id_name",
            table: "sections",
            columns: new[] { "class_id", "name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_sections_class_teacher_id",
            table: "sections",
            column: "class_teacher_id");

        migrationBuilder.CreateIndex(
            name: "ix_sections_school_id",
            table: "sections",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_staff_school_id",
            table: "staff",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_staff_school_id_employee_no",
            table: "staff",
            columns: new[] { "school_id", "employee_no" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_staff_user_id",
            table: "staff",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_subjects_school_id",
            table: "subjects",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_subjects_school_id_name",
            table: "subjects",
            columns: new[] { "school_id", "name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_teacher_assignments_school_id",
            table: "teacher_assignments",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_teacher_assignments_section_id",
            table: "teacher_assignments",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_teacher_assignments_session_id_section_id_subject_id",
            table: "teacher_assignments",
            columns: new[] { "session_id", "section_id", "subject_id" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_teacher_assignments_session_id_staff_id",
            table: "teacher_assignments",
            columns: new[] { "session_id", "staff_id" });

        migrationBuilder.CreateIndex(
            name: "ix_teacher_assignments_staff_id",
            table: "teacher_assignments",
            column: "staff_id");

        migrationBuilder.CreateIndex(
            name: "ix_teacher_assignments_subject_id",
            table: "teacher_assignments",
            column: "subject_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "class_subjects");

        migrationBuilder.DropTable(
            name: "teacher_assignments");

        migrationBuilder.DropTable(
            name: "academic_sessions");

        migrationBuilder.DropTable(
            name: "sections");

        migrationBuilder.DropTable(
            name: "subjects");

        migrationBuilder.DropTable(
            name: "classes");

        migrationBuilder.DropTable(
            name: "staff");
    }
}
